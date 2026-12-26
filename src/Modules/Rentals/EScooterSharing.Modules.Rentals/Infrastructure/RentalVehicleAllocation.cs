using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Rentals.Domain;

namespace EScooterSharing.Modules.Rentals.Infrastructure;

/// <summary>
/// Keeps Fleet's allocation in step with a rental, inside the rental's own transaction (ADR-006): a rental that ends
/// and the vehicle it frees are one write.
/// </summary>
/// <remarks>
/// Call it after saving the rental. Everyone then locks in the same order (rental row, then vehicle), so an unlock ack
/// and the timeout sweeper racing for one rental cannot deadlock.
/// </remarks>
internal sealed partial class RentalVehicleAllocation(
    RentalsDbContext db, IFleetAllocationApi allocations, ILogger<RentalVehicleAllocation> logger)
{
    public async Task FollowAsync(Rental rental, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rental);
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("The allocation may only change in the rental's transaction.");
        var owner = AllocationOwner.Rental(rental.Id.Value);

        if (rental.Status == RentalStatus.Active)
        {
            if (!await allocations.StartTripAsync(rental.VehicleId, owner, transaction, cancellationToken))
            {
                LogNotHeld(logger, rental.Id.Value, rental.VehicleId.Value);
            }
        }
        else if (!rental.IsOpen)
        {
            await allocations.ReleaseAsync(rental.VehicleId, owner, transaction, cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rental {RentalId} started but holds no allocation of vehicle {VehicleId}")]
    private static partial void LogNotHeld(ILogger logger, Guid rentalId, Guid vehicleId);
}
