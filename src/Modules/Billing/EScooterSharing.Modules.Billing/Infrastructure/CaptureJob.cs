using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Billing.Payments;

namespace EScooterSharing.Modules.Billing.Infrastructure;

/// <summary>
/// Takes the money for priced rides (FR-PY-03, FR-PY-04). The pending capture lives in the database, so a provider
/// outage or a restart loses nothing. One payment per transaction, locked with <c>FOR UPDATE SKIP LOCKED</c>, so
/// several replicas never work on the same one.
/// </summary>
/// <remarks>
/// A timeout leaves the outcome unknown, and if our commit fails the row still says pending. Both are covered by
/// asking the provider first what became of the rental's capture key, and capturing only if it never got it.
/// </remarks>
internal sealed partial class CaptureJob(
    BillingDbContext db,
    IPaymentProvider provider,
    IOptions<CaptureOptions> options,
    ILogger<CaptureJob> logger)
{
    /// <returns>How many due payments were tried.</returns>
    public async Task<int> RunOnceAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tried = 0;
        while (tried < options.Value.BatchSize && await TryCaptureNextAsync(now, cancellationToken))
        {
            tried++;
        }

        return tried;
    }

    private async Task<bool> TryCaptureNextAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var ids = await db.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.payments
                WHERE status = 'capture_pending' AND next_capture_at <= {now}
                ORDER BY next_capture_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return false;
        }

        var id = new PaymentId(ids[0]);
        var payment = await db.Payments.SingleAsync(p => p.Id == id, cancellationToken);
        var outcome = await CaptureAsync(payment, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        BillingTelemetry.Captures.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
        return true;
    }

    private async Task<string> CaptureAsync(Payment payment, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = Payment.CaptureKey(payment.RentalId);
        try
        {
            var result = await provider.FindCaptureAsync(key, cancellationToken)
                ?? await provider.CaptureAsync(payment.ProviderRef!, payment.ToCapture, key, cancellationToken);
            if (result.Approved)
            {
                payment.ConfirmCapture(now);
                return "captured";
            }

            // Nothing will be taken from this hold, so it goes back to the card; the price stays as debt.
            await provider.ReleaseAsync(payment.ProviderRef!, Payment.ReleaseKey(payment.RentalId), cancellationToken);
            payment.DeclineCapture(result.DeclineCode!, now);
            LogDeclined(logger, payment.RentalId, result.DeclineCode!);
            return "declined";
        }
        catch (PaymentProviderUnavailableException ex)
        {
            payment.PostponeCapture(now, options.Value.InitialRetryDelay, options.Value.MaxRetryDelay);
            LogPostponed(logger, ex, payment.RentalId, payment.NextCaptureAt);
            return "postponed";
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId}: the capture was declined ({Code}); recorded as debt")]
    private static partial void LogDeclined(ILogger logger, Guid rentalId, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rental {RentalId}: no answer from the payment provider; next capture attempt at {NextAttemptAt}")]
    private static partial void LogPostponed(ILogger logger, Exception exception, Guid rentalId, DateTimeOffset? nextAttemptAt);
}
