using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Modules.Rentals.Infrastructure;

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

internal sealed class TripStartedMapper : DomainEventMapper<TripStartedDomainEvent>
{
    protected override IIntegrationEvent Map(TripStartedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new TripStarted
        {
            RentalId = domainEvent.RentalId.Value,
            VehicleId = domainEvent.VehicleId.Value,
            UserId = domainEvent.UserId.Value,
            StartedAt = domainEvent.StartedAt,
            StartLocation = domainEvent.StartLocation,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class RentalUnlockFailedMapper : DomainEventMapper<RentalUnlockFailedDomainEvent>
{
    protected override IIntegrationEvent Map(RentalUnlockFailedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new RentalUnlockFailed
        {
            RentalId = domainEvent.RentalId.Value,
            VehicleId = domainEvent.VehicleId.Value,
            Reason = domainEvent.Reason,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class TripEndedMapper : DomainEventMapper<TripEndedDomainEvent>
{
    protected override IIntegrationEvent Map(TripEndedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new TripEnded
        {
            RentalId = domainEvent.RentalId.Value,
            VehicleId = domainEvent.VehicleId.Value,
            UserId = domainEvent.UserId.Value,
            PricingPlanId = domainEvent.PricingPlanId,
            StartedAt = domainEvent.StartedAt,
            EndedAt = domainEvent.EndedAt,
            LocationVerified = domainEvent.LocationVerified,
            LockConfirmed = domainEvent.LockConfirmed,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

/// <summary>The compensating lock after a late unlock ack (§9.2.6) and the lock at the end of a ride travel like the unlock: Outbox → Telemetry.</summary>
internal sealed class LockRequestedMapper : DomainEventMapper<LockRequestedDomainEvent>
{
    protected override IIntegrationEvent Map(LockRequestedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new DeviceCommandRequested
        {
            CommandId = domainEvent.CommandId,
            VehicleId = domainEvent.VehicleId.Value,
            Type = DeviceCommandTypes.Lock,
            ExpiresAt = domainEvent.ExpiresAt,
            CorrelationId = domainEvent.RentalId.Value,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
