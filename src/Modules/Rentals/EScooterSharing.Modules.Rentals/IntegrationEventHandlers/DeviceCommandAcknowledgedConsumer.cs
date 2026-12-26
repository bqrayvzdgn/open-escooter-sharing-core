using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Modules.Rentals.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>rentals.device-command-acknowledged</c>. The scooter's answer to a command this module sent
/// (ARCHITECTURE.md §9.2): an unlock <c>ok</c> starts the trip, an unlock <c>rejected</c> fails the rental, and an unlock
/// <c>ok</c> for a rental that already failed is answered with one compensating <c>lock</c>.
/// </summary>
/// <remarks>
/// <para>
/// Racing the sweeper: both change the same <c>rentals</c> row, guarded by <c>xmin</c>. If the sweeper commits first,
/// this save throws <c>DbUpdateConcurrencyException</c>, the transaction (Inbox row included) rolls back and
/// MassTransit retries; the retry reads <c>unlock_failed</c> and takes the compensation path (K33). If the ack commits
/// first, the sweeper's <c>FOR UPDATE SKIP LOCKED</c> no longer sees the row as pending.
/// </para>
/// <para>
/// Twice the same message: the Inbox skips it. The same answer under a new event id: the state machine refuses the
/// second start, and the compensation is sent at most once (the rental already has a <c>lock</c> command).
/// </para>
/// </remarks>
internal sealed partial class DeviceCommandAcknowledgedConsumer : IdempotentConsumer<DeviceCommandAcknowledged, RentalsDbContext>
{
    private readonly IFleetModuleApi _fleet;
    private readonly RentalVehicleAllocation _allocation;
    private readonly TimeProvider _timeProvider;
    private readonly IOptions<RentalsOptions> _options;
    private readonly ILogger<DeviceCommandAcknowledgedConsumer> _logger;

    public DeviceCommandAcknowledgedConsumer(
        RentalsDbContext dbContext,
        IFleetModuleApi fleet,
        RentalVehicleAllocation allocation,
        TimeProvider timeProvider,
        IOptions<RentalsOptions> options,
        ILogger<DeviceCommandAcknowledgedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _fleet = fleet;
        _allocation = allocation;
        _timeProvider = timeProvider;
        _options = options;
        _logger = logger;
    }

    protected override async Task HandleAsync(DeviceCommandAcknowledged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var rental = await DbContext.Rentals.SingleOrDefaultAsync(r => r.Commands.Any(c => c.CommandId == message.CommandId), cancellationToken);
        if (rental is null)
        {
            // Zones' speed-limit commands share the topic; they are not ours.
            LogNotOurs(_logger, message.CommandId);
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var ok = message.Result == DeviceCommandResults.Ok;
        if (message.Type == DeviceCommandTypes.Lock && ok && rental.ConfirmLock(message.CommandId, now).IsSuccess)
        {
            // Completes an ending ride, which frees the vehicle in the same transaction.
            await DbContext.SaveChangesAsync(cancellationToken);
            await _allocation.FollowAsync(rental, cancellationToken);
            return;
        }

        if (message.Type != DeviceCommandTypes.Unlock)
        {
            rental.RecordCommandAnswer(message.CommandId, ok, now);
            return;
        }

        if (!ok)
        {
            if (rental.FailUnlock(RentalUnlockFailureReasons.Rejected, now).IsFailure)
            {
                LogIgnored(_logger, rental.Id.Value, rental.Status);
                return;
            }

            await DbContext.SaveChangesAsync(cancellationToken);
            await _allocation.FollowAsync(rental, cancellationToken);
            return;
        }

        if (rental.Status == RentalStatus.UnlockFailed)
        {
            rental.CompensateLateUnlock(message.CommandId, now, _options.Value.CompensationLockTimeout);
            RentalsTelemetry.LateUnlockCompensations.Add(1);
            LogLateAck(_logger, rental.Id.Value);
            return;
        }

        var vehicle = await _fleet.GetVehicleAsync(rental.VehicleId, cancellationToken);
        var result = rental.ConfirmUnlock(message.CommandId, vehicle?.LastLocation, now);
        if (result.IsFailure)
        {
            LogIgnored(_logger, rental.Id.Value, rental.Status);
            return;
        }

        await DbContext.SaveChangesAsync(cancellationToken);
        await _allocation.FollowAsync(rental, cancellationToken);

        if (rental.UnlockRequestedAt is { } requestedAt)
        {
            RentalsTelemetry.UnlockAckLatency.Record((now - requestedAt).TotalMilliseconds);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Ack for command {CommandId} belongs to no rental; ignored")]
    private static partial void LogNotOurs(ILogger logger, Guid commandId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Unlock ack for rental {RentalId} ignored: it is already {Status}")]
    private static partial void LogIgnored(ILogger logger, Guid rentalId, RentalStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Late unlock ack for failed rental {RentalId}; sending a compensating lock")]
    private static partial void LogLateAck(ILogger logger, Guid rentalId);
}
