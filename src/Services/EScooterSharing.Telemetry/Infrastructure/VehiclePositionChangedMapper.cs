using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Telemetry.Contracts.Vehicles;
using EScooterSharing.Telemetry.Devices;

namespace EScooterSharing.Telemetry.Infrastructure;

/// <summary>Turns the internal <see cref="DevicePositionReported"/> into the public <see cref="VehiclePositionChanged"/>.</summary>
internal sealed class VehiclePositionChangedMapper : DomainEventMapper<DevicePositionReported>
{
    protected override IIntegrationEvent Map(DevicePositionReported domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var reading = domainEvent.Reading;
        return new VehiclePositionChanged
        {
            VehicleId = domainEvent.VehicleId,
            Location = new GeoPoint(reading.Lat, reading.Lon),
            AccuracyM = reading.AccuracyM,
            SpeedKph = reading.SpeedKph,
            BatteryPct = reading.BatteryPct,
            DeviceTs = reading.DeviceTs,
            IsOnTrip = !reading.Locked,
            Epoch = reading.Epoch,
            Seq = reading.Seq,
            OccurredAt = reading.DeviceTs,
        };
    }
}
