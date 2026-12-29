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
using EScooterSharing.BuildingBlocks.Infrastructure.Redis;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Features.GetNearbyVehicles;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Infrastructure.Geo;
using EScooterSharing.Modules.Fleet.Seeding;

namespace EScooterSharing.Modules.Fleet;

/// <summary>
/// Modülün tek public tipi (CLAUDE.md): host yalnızca <see cref="AddFleetModule"/> ve
/// <see cref="MapFleetEndpoints"/> çağırır, içerisi hakkında başka hiçbir şey bilmez.
/// </summary>
public static class FleetModule
{
    /// <summary>Modülün <c>ActivitySource</c> ve <c>Meter</c> adı; host bunu OpenTelemetry'ye kaydeder.</summary>
    public const string TelemetryName = "EScooterSharing.Fleet";

    /// <summary>Host'un bu modülün integration event tüketicilerini bulmak için taradığı assembly.</summary>
    public static Assembly Assembly => typeof(FleetModule).Assembly;

    public static IHostApplicationBuilder AddFleetModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<FleetGeoOptions>()
            .BindConfiguration(FleetGeoOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(o => o.DefaultRadiusM <= o.MaxRadiusM, "Fleet:Geo:DefaultRadiusM may not exceed MaxRadiusM.")
            .ValidateOnStart();
        services.AddOptions<FleetSeedOptions>()
            .BindConfiguration(FleetSeedOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<FleetRentabilityOptions>()
            .BindConfiguration(FleetRentabilityOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Hosted service'ler kayıt sırasıyla başlar: migration'lar, seed, Redis haritasının yeniden kurulması, sonra
        // Outbox işleyicisi.
        services.AddModuleMigrations<FleetDbContext>();
        services.AddHostedService<FleetSeedService>();
        services.AddHostedService<GeoIndexRebuildService>();
        services.AddModuleDbContext<FleetDbContext>(postgres, npgsql => npgsql.UseNetTopologySuite());
        services.AddDomainEventMapper<VehicleRegisteredMapper>();
        services.AddDomainEventMapper<VehicleStateChangedMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<FleetSeeder>();
        services.AddScoped<IFleetModuleApi, FleetModuleApi>();
        services.AddScoped<IFleetAllocationApi, FleetAllocationApi>();

        services.AddEScooterSharingRedis(builder.Configuration);
        services.AddSingleton<FleetGeoIndex>();
        services.AddScoped<VehicleGeoProjection>();
        services.AddScoped<PostGisNearbyVehicles>();
        services.AddScoped<GetNearbyVehiclesHandler>();

        return builder;
    }

    /// <summary><c>GET /vehicles/nearby</c> endpoint'ini bağlar. Henüz "araç ekle" endpoint'i yok: araçlar yalnızca seed ile gelir (K16).</summary>
    public static IEndpointRouteBuilder MapFleetEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
