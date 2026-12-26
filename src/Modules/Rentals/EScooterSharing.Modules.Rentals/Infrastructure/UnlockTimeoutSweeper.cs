using System.Diagnostics.CodeAnalysis;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace EScooterSharing.Modules.Rentals.Infrastructure;

/// <summary>
/// Rentals owns the unlock timeout (ARCHITECTURE.md §9.2.4): every rental still <c>unlock_pending</c> after its
/// <c>unlock_deadline</c> becomes <c>unlock_failed</c> (reason <c>timeout</c>), which frees the vehicle and the payment.
/// </summary>
/// <remarks>
/// The deadline lives in the database, so a restart loses nothing and no delayed-message plugin is needed. The rows
/// are taken with <c>FOR UPDATE SKIP LOCKED</c>: several API replicas never fail the same rental twice, and a rental an
/// ack is updating right now is skipped (the ack wins; next sweep it is no longer pending). The current time is a
/// parameter, not SQL <c>now()</c>, so tests decide "now" without waiting (K33).
/// </remarks>
internal sealed partial class UnlockTimeoutSweeper(
    RentalsDbContext dbContext,
    RentalVehicleAllocation allocation,
    IOptions<RentalsOptions> options,
    ILogger<UnlockTimeoutSweeper> logger)
{
    /// <summary>Fails the overdue rentals of one batch; returns how many.</summary>
    public async Task<int> SweepOnceAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var ids = await dbContext.Database
            .SqlQueryRaw<Guid>(OverdueSql(), now, options.Value.UnlockSweepBatchSize)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return 0;
        }

        var rentalIds = ids.Select(id => new RentalId(id)).ToList();
        var rentals = await dbContext.Rentals.Where(r => rentalIds.Contains(r.Id)).ToListAsync(cancellationToken);
        foreach (var rental in rentals)
        {
            if (rental.FailUnlock(RentalUnlockFailureReasons.Timeout, now).IsSuccess)
            {
                LogTimedOut(logger, rental.Id.Value);
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            foreach (var rental in rentals)
            {
                await allocation.FollowAsync(rental, cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            // The rows are locked, so this should not happen; if it does, nothing is lost: the next sweep reads again.
            LogConflict(logger);
            return 0;
        }
        catch (Exception ex) when (IsDeadlock(ex))
        {
            // An ack consumer updated the same rental's command row at this moment and took its locks in the other
            // order; PostgreSQL aborted one of the two. If it was us, the transaction rolls back and the next sweep
            // reads the rental again (by then the ack has usually won). If it was the consumer, MassTransit retries it.
            LogConflict(logger);
            return 0;
        }

        await transaction.CommitAsync(cancellationToken);
        RentalsTelemetry.UnlockTimeouts.Add(rentals.Count);
        return rentals.Count;
    }

    private static bool IsDeadlock(Exception ex)
    {
        for (var inner = ex; inner is not null; inner = inner.InnerException)
        {
            if (inner is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
            {
                return true;
            }
        }

        return false;
    }

    private string OverdueSql()
    {
        // Schema and table come from the EF model (code), never from input; the values are parameters {0} and {1}.
        var entityType = dbContext.Model.FindEntityType(typeof(Rental))!;
        var table = $"\"{entityType.GetSchema()}\".\"{entityType.GetTableName()}\"";
        return $$"""
            SELECT id AS "Value" FROM {{table}}
            WHERE status = 'unlock_pending' AND unlock_deadline < {0}
            ORDER BY unlock_deadline
            LIMIT {1}
            FOR UPDATE SKIP LOCKED
            """;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} got no unlock ack before its deadline; unlock failed")]
    private static partial void LogTimedOut(ILogger logger, Guid rentalId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unlock sweep hit a concurrent change; it will read again next time")]
    private static partial void LogConflict(ILogger logger);
}

/// <summary>Runs <see cref="UnlockTimeoutSweeper"/> and <see cref="EndTimeoutSweeper"/> every <see cref="RentalsOptions.UnlockSweepInterval"/>.</summary>
internal sealed partial class RentalTimeoutService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<RentalsOptions> options,
    ILogger<RentalTimeoutService> logger) : BackgroundService
{
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transient failure (database down) must not stop the loop; it is logged and retried.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var swept = 0;
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<UnlockTimeoutSweeper>();
                swept = await sweeper.SweepOnceAsync(timeProvider.GetUtcNow(), stoppingToken);
                var ending = scope.ServiceProvider.GetRequiredService<EndTimeoutSweeper>();
                swept = Math.Max(swept, await ending.SweepOnceAsync(timeProvider.GetUtcNow(), stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogSweepFailed(logger, ex);
            }

            if (swept < options.Value.UnlockSweepBatchSize)
            {
                try
                {
                    await Task.Delay(options.Value.UnlockSweepInterval, timeProvider, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unlock timeout sweep failed; retrying after the interval")]
    private static partial void LogSweepFailed(ILogger logger, Exception exception);
}
