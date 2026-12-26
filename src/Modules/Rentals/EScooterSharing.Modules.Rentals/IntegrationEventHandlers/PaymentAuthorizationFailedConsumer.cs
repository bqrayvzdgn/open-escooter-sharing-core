using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>rentals.payment-authorization-failed</c>. Billing's answer to <c>RentalRequested</c>.
/// </summary>
/// <remarks>
/// Twice the same message: the Inbox skips it. The same answer under a new event id: the rental has left
/// <c>payment_pending</c>, the state machine refuses, nothing is sent again (one unlock command per rental).
/// </remarks>
internal sealed partial class PaymentAuthorizationFailedConsumer : IdempotentConsumer<PaymentAuthorizationFailed, RentalsDbContext>
{
    private readonly RentalVehicleAllocation _allocation;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PaymentAuthorizationFailedConsumer> _logger;

    public PaymentAuthorizationFailedConsumer(RentalsDbContext dbContext, RentalVehicleAllocation allocation, TimeProvider timeProvider, ILogger<PaymentAuthorizationFailedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _allocation = allocation;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task HandleAsync(PaymentAuthorizationFailed message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var rentalId = new RentalId(message.RentalId);
        var rental = await DbContext.Rentals.SingleOrDefaultAsync(r => r.Id == rentalId, cancellationToken);
        if (rental is null)
        {
            LogUnknownRental(_logger, message.RentalId);
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var result = rental.CancelPayment(message.Reason, now);
        if (result.IsFailure)
        {
            LogIgnored(_logger, message.RentalId, rental.Status);
            return;
        }

        await DbContext.SaveChangesAsync(cancellationToken);
        await _allocation.FollowAsync(rental, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PaymentAuthorizationFailed for unknown rental {RentalId} ignored")]
    private static partial void LogUnknownRental(ILogger logger, Guid rentalId);

    [LoggerMessage(Level = LogLevel.Information, Message = "PaymentAuthorizationFailed for rental {RentalId} ignored: it is already {Status}")]
    private static partial void LogIgnored(ILogger logger, Guid rentalId, RentalStatus status);
}
