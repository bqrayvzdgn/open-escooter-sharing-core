using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Billing.Features.AddPaymentMethod;
using EScooterSharing.Modules.Billing.Features.GetPayment;
using EScooterSharing.Modules.Billing.Features.ListPaymentMethods;
using EScooterSharing.Modules.Billing.Infrastructure;
using EScooterSharing.Modules.Billing.IntegrationEventHandlers;
using EScooterSharing.Modules.Billing.Payments;
using EScooterSharing.Modules.Billing.Seeding;

namespace EScooterSharing.Modules.Billing;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddBillingModule"/> and
/// <see cref="MapBillingEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class BillingModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "EScooterSharing.Billing";

    /// <summary>The assembly the host scans for this module's integration event consumers.</summary>
    public static Assembly Assembly => typeof(BillingModule).Assembly;

    public static IHostApplicationBuilder AddBillingModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<BillingSeedOptions>().BindConfiguration(BillingSeedOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<FakePaymentProviderOptions>().BindConfiguration(FakePaymentProviderOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        services.AddOptions<CaptureOptions>().BindConfiguration(CaptureOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // Hosted services start in registration order: migrations first, then the default plan.
        services.AddModuleMigrations<BillingDbContext>();
        services.AddHostedService<BillingSeedService>();
        services.AddModuleDbContext<BillingDbContext>(postgres);
        services.AddDomainEventMapper<PaymentAuthorizedMapper>();
        services.AddDomainEventMapper<PaymentAuthorizationFailedMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<FakePaymentProvider>();
        services.AddSingleton<IPaymentProvider>(sp => sp.GetRequiredService<FakePaymentProvider>());
        services.AddScoped<IBillingModuleApi, BillingModuleApi>();
        services.AddScoped<PreAuthorizationRelease>();
        services.AddScoped<AddPaymentMethodHandler>();
        services.AddScoped<ListPaymentMethodsHandler>();
        services.AddScoped<GetPaymentHandler>();
        services.AddScoped<CaptureJob>();
        services.AddHostedService<CaptureService>();

        return builder;
    }

    /// <summary>Maps <c>/payment-methods</c> and <c>/payments</c>. Pricing plans have no endpoint yet (roles come in Faz 6).</summary>
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
