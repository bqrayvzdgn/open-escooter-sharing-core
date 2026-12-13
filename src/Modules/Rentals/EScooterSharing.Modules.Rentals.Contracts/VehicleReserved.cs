using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Rentals.Contracts;

/// <summary>
/// A rental now holds the vehicle (its payment is authorized). Fleet moves it to MDS <c>reserved</c>, which takes it
/// off the map (ARCHITECTURE.md §8.2).
/// </summary>
public sealed record VehicleReserved : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    public required Guid VehicleId { get; init; }

    /// <summary>When the hold ends unless the ride starts: the unlock deadline (instant mode) or the reservation's end (4.5).</summary>
    public required DateTimeOffset ExpiresAt { get; init; }
}
