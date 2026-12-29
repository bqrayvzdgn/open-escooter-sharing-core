using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <summary>Modül içi domain event'i public <see cref="VehicleRegistered"/> event'ine çevirir.</summary>
internal sealed class VehicleRegisteredMapper : DomainEventMapper<VehicleRegisteredDomainEvent>
{
    protected override IIntegrationEvent Map(VehicleRegisteredDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new VehicleRegistered
        {
            VehicleId = domainEvent.VehicleId.Value,
            VehicleTypeId = domainEvent.VehicleTypeId.Value,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
