using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Modules.Rentals.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>rentals.device-command-expired</c>. Telemetry gave up on an unlock: the rental fails as a timeout, the same
/// outcome as <c>UnlockTimeoutSweeper</c>. Whichever comes first wins; the other finds the rental no longer
/// <c>unlock_pending</c> and changes nothing (K33).
/// </summary>
internal sealed partial class DeviceCommandExpiredConsumer : IdempotentConsumer<DeviceCommandExpired, RentalsDbContext>
{
    private readonly RentalVehicleAllocation _allocation;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DeviceCommandExpiredConsumer> _logger;

    public DeviceCommandExpiredConsumer(RentalsDbContext dbContext, RentalVehicleAllocation allocation, TimeProvider timeProvider, ILogger<DeviceCommandExpiredConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _allocation = allocation;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task HandleAsync(DeviceCommandExpired message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Type != DeviceCommandTypes.Unlock)
        {
            return;
        }

        var rental = await DbContext.Rentals.SingleOrDefaultAsync(r => r.Commands.Any(c => c.CommandId == message.CommandId), cancellationToken);
        if (rental is null)
        {
            return;
        }

        if (rental.FailUnlock(RentalUnlockFailureReasons.Timeout, _timeProvider.GetUtcNow()).IsFailure)
        {
            LogIgnored(_logger, rental.Id.Value, rental.Status);
            return;
        }

        await DbContext.SaveChangesAsync(cancellationToken);
        await _allocation.FollowAsync(rental, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Expired unlock for rental {RentalId} ignored: it is already {Status}")]
    private static partial void LogIgnored(ILogger logger, Guid rentalId, RentalStatus status);
}
