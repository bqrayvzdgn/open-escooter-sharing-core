using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Identity.Features.GetMe;
using EScooterSharing.Modules.Identity.Features.Login;
using EScooterSharing.Modules.Identity.Features.Logout;
using EScooterSharing.Modules.Identity.Features.Refresh;
using EScooterSharing.Modules.Identity.Features.Register;
using EScooterSharing.Modules.Identity.Infrastructure;

namespace EScooterSharing.Modules.Identity;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddIdentityModule"/> and
/// <see cref="MapIdentityEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class IdentityModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "EScooterSharing.Identity";

    /// <summary>The assembly the host scans for this module's integration event consumers (none yet).</summary>
    public static Assembly Assembly => typeof(IdentityModule).Assembly;

    /// <remarks>
    /// Requires <c>AddEScooterSharingAuthentication</c> (the shared <c>JwtOptions</c>) to be registered by the host.
    /// </remarks>
    public static IHostApplicationBuilder AddIdentityModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<IdentityModuleOptions>()
            .BindConfiguration(IdentityModuleOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Migrations first: the Outbox processor registered by AddModuleDbContext needs its tables.
        services.AddModuleMigrations<IdentityDbContext>();
        services.AddModuleDbContext<IdentityDbContext>(postgres);
        services.AddDomainEventMapper<UserRegisteredMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<PasswordService>();
        services.AddSingleton<AccessTokenFactory>();

        services.AddScoped<RegisterHandler>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<RefreshHandler>();
        services.AddScoped<LogoutHandler>();
        services.AddScoped<GetMeHandler>();

        return builder;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
