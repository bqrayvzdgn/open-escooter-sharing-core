using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Zones.Contracts;
using EScooterSharing.Modules.Zones.Evaluation;
using EScooterSharing.Modules.Zones.Import;
using EScooterSharing.Modules.Zones.Infrastructure;
using EScooterSharing.Modules.Zones.Seeding;

namespace EScooterSharing.Modules.Zones;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddZonesModule"/> and
/// <see cref="MapZonesEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class ZonesModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "EScooterSharing.Zones";

    /// <summary>The assembly the host scans for this module's integration event consumers.</summary>
    public static Assembly Assembly => typeof(ZonesModule).Assembly;

    public static IHostApplicationBuilder AddZonesModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<ZonesSeedOptions>().BindConfiguration(ZonesSeedOptions.SectionName).ValidateOnStart();
        services.AddOptions<ZonesEvaluationOptions>().BindConfiguration(ZonesEvaluationOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // Hosted services start in registration order: migrations first, then the sample import.
        services.AddModuleMigrations<ZonesDbContext>();
        services.AddHostedService<ZonesSeedService>();
        services.AddModuleDbContext<ZonesDbContext>(postgres, npgsql => npgsql.UseNetTopologySuite());

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ZoneImporter>();
        services.AddScoped<IZonesModuleApi, ZoneEvaluator>();

        return builder;
    }

    /// <summary>Maps <c>GET /zones/evaluate</c>; zones themselves come from a GBFS file, not over HTTP (3.1).</summary>
    public static IEndpointRouteBuilder MapZonesEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
