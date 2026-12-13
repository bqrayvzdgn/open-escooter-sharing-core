using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Rentals.Contracts;
using ScooterShare.Modules.Rentals.Domain;
using ScooterShare.Telemetry.Contracts.Commands;

namespace ScooterShare.Modules.Rentals.Infrastructure;

internal sealed class RentalRequestedMapper : DomainEventMapper<RentalRequestedDomainEvent>
{
    protected override IIntegrationEvent Map(RentalRequestedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new RentalRequested
        {
            RentalId = domainEvent.RentalId.Value,
            UserId = domainEvent.UserId.Value,
            VehicleId = domainEvent.VehicleId.Value,
            PricingPlanId = domainEvent.PricingPlanId,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

/// <summary>The unlock command leaves through the Outbox too: no MQTT and no direct publish in the monolith.</summary>
internal sealed class UnlockRequestedMapper : DomainEventMapper<UnlockRequestedDomainEvent>
{
    protected override IIntegrationEvent Map(UnlockRequestedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new DeviceCommandRequested
        {
            CommandId = domainEvent.CommandId,
            VehicleId = domainEvent.VehicleId.Value,
            Type = DeviceCommandTypes.Unlock,
            ExpiresAt = domainEvent.ExpiresAt,
            CorrelationId = domainEvent.RentalId.Value,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class VehicleReservedMapper : DomainEventMapper<VehicleReservedDomainEvent>
{
    protected override IIntegrationEvent Map(VehicleReservedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new VehicleReserved
        {
            RentalId = domainEvent.RentalId.Value,
            VehicleId = domainEvent.VehicleId.Value,
            ExpiresAt = domainEvent.ExpiresAt,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
