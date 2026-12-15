using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;

namespace EScooterSharing.BuildingBlocks.Tests.Persistence;

/// <summary>
/// ARCHITECTURE.md K32: one connection pool per process. Building the data source and the contexts opens no
/// connection, so these stay unit tests; the effect under load is proven by <c>DoubleRentalRaceTests</c>.
/// </summary>
[Trait("Category", "Unit")]
public sealed class PostgresDataSourceTests
{
    private const string ConnectionString = "Host=localhost;Database=escootersharing;Username=escootersharing";

    [Fact]
    public void AddModuleDbContext_ForTwoModules_SharesOneDataSourceWithTheConfiguredPoolSize()
    {
        // Arrange
        var services = Services(maxPoolSize: "7");
        services.AddModuleDbContext<FirstDbContext>(ConnectionString);
        services.AddModuleDbContext<SecondDbContext>(ConnectionString, npgsql => npgsql.UseNetTopologySuite());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var first = (NpgsqlConnection)scope.ServiceProvider.GetRequiredService<FirstDbContext>().Database.GetDbConnection();
        var second = (NpgsqlConnection)scope.ServiceProvider.GetRequiredService<SecondDbContext>().Database.GetDbConnection();

        // Assert
        services.Count(d => d.ServiceType == typeof(NpgsqlDataSource)).ShouldBe(1);
        new NpgsqlConnectionStringBuilder(first.ConnectionString).MaxPoolSize.ShouldBe(7);
        new NpgsqlConnectionStringBuilder(second.ConnectionString).MaxPoolSize.ShouldBe(7);
    }

    [Fact]
    public void AddPostgresDataSource_WithAnotherConnectionString_Throws()
    {
        // Arrange
        var services = Services(maxPoolSize: "7");
        services.AddPostgresDataSource(ConnectionString);

        // Act
        var act = () => services.AddPostgresDataSource("Host=elsewhere;Database=other;Username=someone");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void Options_WhenMaxPoolSizeIsMissing_FailValidation()
    {
        // Arrange
        var services = Services(maxPoolSize: null);
        services.AddPostgresDataSource(ConnectionString);
        using var provider = services.BuildServiceProvider();

        // Act
        var act = () => provider.GetRequiredService<IOptions<PostgresOptions>>().Value;

        // Assert
        act.ShouldThrow<OptionsValidationException>();
    }

    private static ServiceCollection Services(string? maxPoolSize)
    {
        var settings = new Dictionary<string, string?>();
        if (maxPoolSize is not null)
        {
            settings["Postgres:MaxPoolSize"] = maxPoolSize;
        }

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddLogging();
        return services;
    }

    private sealed class FirstDbContext(DbContextOptions<FirstDbContext> options) : ModuleDbContext(options)
    {
        public override string Schema => "first";
    }

    private sealed class SecondDbContext(DbContextOptions<SecondDbContext> options) : ModuleDbContext(options)
    {
        public override string Schema => "second";
    }
}
