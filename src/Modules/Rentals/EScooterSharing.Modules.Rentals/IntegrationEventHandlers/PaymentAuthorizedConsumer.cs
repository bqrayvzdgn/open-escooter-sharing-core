using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>rentals.payment-authorized</c>. Billing's answer to <c>RentalRequested</c>.
/// </summary>
/// <remarks>
/// Twice the same message: the Inbox skips it. The same answer under a new event id: the rental has left
/// <c>payment_pending</c>, the state machine refuses, nothing is sent again (one unlock command per rental).
/// </remarks>
internal sealed partial class PaymentAuthorizedConsumer : IdempotentConsumer<PaymentAuthorized, RentalsDbContext>
{
    private readonly TimeProvider _timeProvider;
    private readonly IOptions<RentalsOptions> _options;
    private readonly ILogger<PaymentAuthorizedConsumer> _logger;

    public PaymentAuthorizedConsumer(RentalsDbContext dbContext, TimeProvider timeProvider, IOptions<RentalsOptions> options, ILogger<PaymentAuthorizedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _timeProvider = timeProvider;
        _options = options;
        _logger = logger;
    }

    protected override async Task HandleAsync(PaymentAuthorized message, CancellationToken cancellationToken)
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
        var result = rental.ConfirmPayment(now, _options.Value.UnlockTimeout);
        if (result.IsFailure)
        {
            LogIgnored(_logger, message.RentalId, rental.Status);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PaymentAuthorized for unknown rental {RentalId} ignored")]
    private static partial void LogUnknownRental(ILogger logger, Guid rentalId);

    [LoggerMessage(Level = LogLevel.Information, Message = "PaymentAuthorized for rental {RentalId} ignored: it is already {Status}")]
    private static partial void LogIgnored(ILogger logger, Guid rentalId, RentalStatus status);
}
