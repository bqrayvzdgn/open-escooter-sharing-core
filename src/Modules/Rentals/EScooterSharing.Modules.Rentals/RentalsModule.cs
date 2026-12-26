using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Rentals.Features.EndRental;
using EScooterSharing.Modules.Rentals.Features.GetRental;
using EScooterSharing.Modules.Rentals.Features.StartRental;
using EScooterSharing.Modules.Rentals.Infrastructure;

namespace EScooterSharing.Modules.Rentals;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddRentalsModule"/> and
/// <see cref="MapRentalsEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class RentalsModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "EScooterSharing.Rentals";

    /// <summary>The assembly the host scans for this module's integration event consumers.</summary>
    public static Assembly Assembly => typeof(RentalsModule).Assembly;

    public static IHostApplicationBuilder AddRentalsModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<RentalsOptions>().BindConfiguration(RentalsOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        services.AddModuleMigrations<RentalsDbContext>();
        services.AddModuleDbContext<RentalsDbContext>(postgres);
        services.AddDomainEventMapper<RentalRequestedMapper>();
        services.AddDomainEventMapper<UnlockRequestedMapper>();
        services.AddDomainEventMapper<TripStartedMapper>();
        services.AddDomainEventMapper<RentalUnlockFailedMapper>();
        services.AddDomainEventMapper<LockRequestedMapper>();
        services.AddDomainEventMapper<TripEndedMapper>();
        services.AddScoped<RentalVehicleAllocation>();
        services.AddScoped<UnlockTimeoutSweeper>();
        services.AddScoped<EndTimeoutSweeper>();
        services.AddHostedService<RentalTimeoutService>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<StartRentalHandler>();
        services.AddScoped<GetRentalHandler>();
        services.AddScoped<EndRentalHandler>();

        return builder;
    }

    /// <summary>Maps <c>POST /rentals</c>, <c>POST /rentals/{id}/end</c> and <c>GET /rentals/{id}</c>.</summary>
    public static IEndpointRouteBuilder MapRentalsEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
