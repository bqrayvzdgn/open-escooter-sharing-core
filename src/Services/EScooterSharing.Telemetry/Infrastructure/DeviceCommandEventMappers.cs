using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Telemetry.Commands;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Telemetry.Infrastructure;

internal sealed class DeviceCommandAcknowledgedMapper : DomainEventMapper<DeviceCommandAcknowledgedDomainEvent>
{
    protected override IIntegrationEvent Map(DeviceCommandAcknowledgedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var command = domainEvent.Command;
        return new DeviceCommandAcknowledged
        {
            CommandId = command.CommandId,
            VehicleId = command.VehicleId,
            Type = command.Type,
            Result = command.Result!,
            Reason = command.Reason,
            DeviceTs = domainEvent.DeviceTs,
            AfterExpiry = domainEvent.AfterExpiry,
            CorrelationId = command.CorrelationId,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class DeviceCommandExpiredMapper : DomainEventMapper<DeviceCommandExpiredDomainEvent>
{
    protected override IIntegrationEvent Map(DeviceCommandExpiredDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var command = domainEvent.Command;
        return new DeviceCommandExpired
        {
            CommandId = command.CommandId,
            VehicleId = command.VehicleId,
            Type = command.Type,
            Attempts = command.Attempts,
            CorrelationId = command.CorrelationId,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
