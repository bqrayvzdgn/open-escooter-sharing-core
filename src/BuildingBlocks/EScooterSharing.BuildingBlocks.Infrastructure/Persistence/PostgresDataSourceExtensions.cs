using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace EScooterSharing.BuildingBlocks.Infrastructure.Persistence;

public static class PostgresDataSourceExtensions
{
    /// <summary>
    /// Registers the process's one <see cref="NpgsqlDataSource"/> (one connection pool) for <paramref name="connectionString"/>.
    /// Every module's <c>DbContext</c> uses it, so the process's connection budget is exactly
    /// <see cref="PostgresOptions.MaxPoolSize"/>. Before this, EF built a separate pool for every distinct
    /// provider configuration (with and without PostGIS), each allowed up to 100 connections (ARCHITECTURE.md K32).
    /// Safe to call once per module: later calls with the same connection string do nothing.
    /// </summary>
    public static IServiceCollection AddPostgresDataSource(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(PostgresConnectionString));
        if (existing is not null)
        {
            if (((PostgresConnectionString)existing.ImplementationInstance!).Value != connectionString)
            {
                throw new InvalidOperationException(
                    "A process uses one PostgreSQL connection string; another one was registered for a module DbContext.");
            }

            return services;
        }

        services.AddSingleton(new PostgresConnectionString(connectionString));
        services.AddOptions<PostgresOptions>().BindConfiguration(PostgresOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            var builder = new NpgsqlDataSourceBuilder(connectionString);
            builder.ConnectionStringBuilder.MaxPoolSize = options.MaxPoolSize;

            // PostGIS types are mapped at the ADO.NET level here; modules that use them also call
            // UseNetTopologySuite() on their EF options so EF knows the CLR types (NTS: X = Lon, Y = Lat, SRID 4326).
            builder.UseNetTopologySuite();
            return builder.Build();
        });
        return services;
    }

    private sealed record PostgresConnectionString(string Value);
}
