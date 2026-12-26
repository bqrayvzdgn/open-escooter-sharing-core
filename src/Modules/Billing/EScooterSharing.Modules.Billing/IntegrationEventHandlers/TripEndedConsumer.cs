using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Billing.Infrastructure;
using EScooterSharing.Modules.Rentals.Contracts;

namespace EScooterSharing.Modules.Billing.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>billing.trip-ended</c>. Prices the ride with the plan it was quoted from and marks the payment for
/// capture; <see cref="CaptureJob"/> takes the money.
/// </summary>
/// <remarks>
/// "What if this message comes twice?" The Inbox skips the same event id. Under a new id the payment is no longer
/// <c>authorized</c>, so nothing changes; two copies at once are settled by <c>xmin</c>.
/// </remarks>
internal sealed partial class TripEndedConsumer : IdempotentConsumer<TripEnded, BillingDbContext>
{
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TripEndedConsumer> _logger;

    public TripEndedConsumer(BillingDbContext dbContext, TimeProvider timeProvider, ILogger<TripEndedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task HandleAsync(TripEnded message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var payment = await DbContext.Payments.SingleOrDefaultAsync(p => p.RentalId == message.RentalId, cancellationToken);
        if (payment is not { Status: PaymentStatus.Authorized })
        {
            LogNothingToCapture(_logger, message.RentalId, payment?.Status);
            return;
        }

        // A missing plan is a bug: throwing keeps the message (error queue) instead of losing the charge.
        var planId = new PricingPlanId(message.PricingPlanId);
        var plan = await DbContext.PricingPlans.AsNoTracking().SingleAsync(p => p.Id == planId, cancellationToken);
        var charge = plan.Price(message.StartedAt, message.EndedAt);
        var requested = payment.RequestCapture(charge.Total, charge.Tax, _timeProvider.GetUtcNow());
        if (requested.IsFailure)
        {
            throw new InvalidOperationException($"Rental {message.RentalId}: {requested.Error!.Message}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rental {RentalId} ended with no held pre-authorization to capture (payment status: {Status}, empty = no payment)")]
    private static partial void LogNothingToCapture(ILogger logger, Guid rentalId, PaymentStatus? status);
}
