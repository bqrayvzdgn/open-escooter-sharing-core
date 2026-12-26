using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;

namespace EScooterSharing.Modules.Rentals.Infrastructure;

/// <summary>
/// Completes rides whose scooter did not confirm the lock within <see cref="RentalsOptions.EndLockWait"/> (ADR-016).
/// Built like <see cref="UnlockTimeoutSweeper"/>: rows are taken with <c>FOR UPDATE SKIP LOCKED</c>, and an ack racing
/// for the same ride is settled by the row lock and <c>xmin</c>.
/// </summary>
internal sealed partial class EndTimeoutSweeper(
    RentalsDbContext dbContext,
    RentalVehicleAllocation allocation,
    IOptions<RentalsOptions> options,
    ILogger<EndTimeoutSweeper> logger)
{
    /// <returns>How many rides were completed.</returns>
    public async Task<int> SweepOnceAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var limit = options.Value.UnlockSweepBatchSize;
        var ids = await dbContext.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM rentals.rentals
                WHERE status = 'ending' AND end_deadline < {now}
                ORDER BY end_deadline
                LIMIT {limit}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return 0;
        }

        var rentalIds = ids.Select(id => new RentalId(id)).ToList();
        var rentals = await dbContext.Rentals.Where(r => rentalIds.Contains(r.Id)).ToListAsync(cancellationToken);
        foreach (var rental in rentals)
        {
            if (rental.CompleteWithoutLock(now).IsSuccess)
            {
                LogCompleted(logger, rental.Id.Value);
            }
        }

        // The rentals first, then their vehicles: the lock order of RentalVehicleAllocation. A failure here (a
        // deadlock with an ack on the command rows) rolls everything back and the next pass reads again.
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var rental in rentals)
        {
            await allocation.FollowAsync(rental, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        RentalsTelemetry.EndsWithoutLock.Add(rentals.Count);
        return rentals.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} got no lock ack in time; completed without it")]
    private static partial void LogCompleted(ILogger logger, Guid rentalId);
}
