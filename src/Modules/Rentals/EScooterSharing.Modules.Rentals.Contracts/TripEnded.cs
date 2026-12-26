using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Rentals.Contracts;

/// <summary>A ride is over and can be charged.</summary>
public sealed record TripEnded : IntegrationEvent
{
    public required Guid RentalId { get; init; }

    public required Guid VehicleId { get; init; }

    public required Guid UserId { get; init; }

    public required Guid PricingPlanId { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>When the rider ended the ride: the price runs to here, not to the lock confirmation.</summary>
    public required DateTimeOffset EndedAt { get; init; }

    /// <summary>False when the parking rules could not be checked because the position was too old.</summary>
    public required bool LocationVerified { get; init; }

    /// <summary>False when the ride completed without the scooter confirming that it locked.</summary>
    public required bool LockConfirmed { get; init; }
}
