using Microsoft.Extensions.DependencyInjection.Extensions;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Telemetry.Commands;
using EScooterSharing.Telemetry.Ingestion;
using EScooterSharing.Telemetry.Infrastructure;
using EScooterSharing.Telemetry.Mqtt;
using EScooterSharing.Telemetry.Provisioning;

namespace EScooterSharing.Telemetry;

internal static class TelemetryServiceRegistration
{
    public const string PostgresConnectionStringName = "Postgres";

    public static IHostApplicationBuilder AddTelemetryService(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString(PostgresConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{PostgresConnectionStringName}' is missing.");

        var services = builder.Services;
        services.AddOptions<MqttOptions>()
            .BindConfiguration(MqttOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<CommandOptions>()
            .BindConfiguration(CommandOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<IngestionOptions>()
            .BindConfiguration(IngestionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<DeviceProvisioningOptions>()
            .BindConfiguration(DeviceProvisioningOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // Hosted services start in registration order: migrations first, then the Outbox processor and the broker setup.
        services.AddModuleMigrations<TelemetryDbContext>();
        services.AddModuleDbContext<TelemetryDbContext>(postgres);
        services.AddDomainEventMapper<VehiclePositionChangedMapper>();
        services.AddDomainEventMapper<DeviceCommandAcknowledgedMapper>();
        services.AddDomainEventMapper<DeviceCommandExpiredMapper>();
        // Before the ingestion services: today's partition must exist when the first rows arrive.
        services.AddSingleton<TelemetryPartitionMaintenance>();
        services.AddHostedService(sp => sp.GetRequiredService<TelemetryPartitionMaintenance>());

        services.AddSingleton<DynamicSecurityClient>();
        services.AddSingleton<BrokerAccessManager>();
        services.AddSingleton<BrokerBootstrapState>();
        services.AddHostedService<BrokerBootstrapService>();

        // Ingestion (2.3): MQTT subscriber → bounded queue → batch writer (PostgreSQL + Outbox).
        services.AddSingleton<IngestionQueue>();
        services.AddSingleton<IngestionState>();
        services.AddScoped<TelemetryBatchPersister>();
        services.AddHostedService<TelemetryBatchWriter>();
        services.AddHostedService<TelemetryIngestionService>();

        // Command gateway (2.7): device_commands table → MQTT, acks back → Outbox.
        services.AddSingleton<CommandGateway>();
        services.AddSingleton<CommandDispatcher>();
        services.AddHostedService<CommandAckListener>();
        services.AddHostedService(sp => sp.GetRequiredService<CommandDispatcher>());

        services.AddHealthChecks()
            .AddNpgSql(postgres, name: "postgres")
            .AddCheck<BrokerAccessHealthCheck>("broker-access")
            .AddCheck<IngestionHealthCheck>("mqtt-ingestion");

        builder.AddEScooterSharingMessaging(typeof(TelemetryServiceRegistration).Assembly);
        return builder;
    }
}
