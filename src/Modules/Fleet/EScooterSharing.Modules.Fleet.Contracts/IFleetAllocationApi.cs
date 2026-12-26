using System.Data.Common;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>
/// The commands that say whom a vehicle belongs to (ADR-006). The one exception to "modules change each other only
/// through events": each call writes inside the caller's <see cref="DbTransaction"/>, so the allocation and the record
/// that holds it (a rental) commit or roll back together. Only the modules the architecture tests name may call it.
/// </summary>
public interface IFleetAllocationApi
{
    /// <summary>
    /// Gives a rentable vehicle to <paramref name="owner"/>, in the <c>reserved</c> phase. The vehicle row stays
    /// locked until the transaction ends, so keep the transaction short.
    /// </summary>
    Task<AllocationResult> AllocateAsync(VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the owner's allocation to <c>on_trip</c>. False if the owner does not hold the vehicle; true if it does,
    /// also when the trip had already started.
    /// </summary>
    Task<bool> StartTripAsync(VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>Ends the owner's allocation. Releasing what the owner does not hold changes nothing.</summary>
    Task ReleaseAsync(VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken);
}

/// <summary>What kind of record holds a vehicle. Field tasks join in step 12.</summary>
public enum AllocationOwnerKind
{
    Rental,
}

/// <summary>The record a vehicle is allocated to, e.g. one rental.</summary>
public sealed record AllocationOwner(AllocationOwnerKind Kind, Guid Id)
{
    public static AllocationOwner Rental(Guid rentalId) => new(AllocationOwnerKind.Rental, rentalId);
}

/// <summary>The answer to <see cref="IFleetAllocationApi.AllocateAsync"/>.</summary>
public enum AllocationResult
{
    Allocated,

    /// <summary>This owner already holds the vehicle: a repeated request, not a failure.</summary>
    AlreadyHeld,

    VehicleNotFound,

    /// <summary>Out of service, unlocked, low on battery or without a known location.</summary>
    NotRentable,

    HeldByAnother,
}
