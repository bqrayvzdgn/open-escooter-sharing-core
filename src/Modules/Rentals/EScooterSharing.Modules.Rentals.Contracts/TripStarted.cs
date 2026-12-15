using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Rentals.Contracts;

/// <summary>
/// The scooter confirmed the unlock and the ride is on (ARCHITECTURE.md §7.1, §8.2). Fleet moves the vehicle to MDS
/// <c>on_trip</c>; Notifications (Phase 5) tells the rider.
/// </summary>
public sealed record TripStarted : IntegrationEvent
{
    public required Guid RentalId { get; init; }
    public required Guid VehicleId { get; init; }
    public required Guid UserId { get; init; }
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>The vehicle's last known position when the ack arrived (the ack itself has none); null if unknown.</summary>
    public GeoPoint? StartLocation { get; init; }
}
