using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Billing.Domain;

internal enum PaymentStatus
{
    /// <summary>The pre-authorization is held on the card.</summary>
    Authorized,

    /// <summary>No hold could be placed; nothing to release.</summary>
    Failed,

    /// <summary>The hold was given back (unlock failed, reservation dropped).</summary>
    Released,

    /// <summary>The ride is priced; the money is not taken yet.</summary>
    CapturePending,

    /// <summary>The money was taken; anything above the hold is left as debt.</summary>
    Captured,

    /// <summary>The provider refused to take the money; the whole price is debt.</summary>
    CaptureFailed,
}

internal sealed record PaymentAuthorizedDomainEvent(Guid RentalId, string AuthorizationId, Money Amount, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record PaymentAuthorizationFailedDomainEvent(Guid RentalId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The money side of one rental: one row per rental (<c>rental_id</c> is unique), so a duplicate
/// <c>RentalRequested</c> can never hold the card twice (K28).
/// </summary>
internal sealed class Payment : AggregateRoot<PaymentId>
{
    public const int MaxReasonLength = 50;
    public const int MaxProviderRefLength = 100;

    /// <summary>For EF Core.</summary>
    private Payment()
        : base(default)
    {
        IdempotencyKey = string.Empty;
    }

    private Payment(PaymentId id, Guid rentalId, UserId userId, PaymentStatus status, DateTimeOffset now)
        : base(id)
    {
        RentalId = rentalId;
        UserId = userId;
        Status = status;
        IdempotencyKey = AuthorizeKey(rentalId);
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid RentalId { get; private set; }

    public UserId UserId { get; private set; }

    public PaymentStatus Status { get; private set; }

    /// <summary>Null when the payment failed before an amount was known (no plan).</summary>
    public long? AuthorizedMinor { get; private set; }

    public string? Currency { get; private set; }

    /// <summary>The provider's authorization id; needed to release or capture the hold.</summary>
    public string? ProviderRef { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>The price of the ride; null until it has ended.</summary>
    public long? AmountMinor { get; private set; }

    /// <summary>The tax inside <see cref="AmountMinor"/>.</summary>
    public long? TaxMinor { get; private set; }

    public long CapturedMinor { get; private set; }

    /// <summary>What the rider still owes for this ride (FR-PY-06).</summary>
    public long DebtMinor { get; private set; }

    public int CaptureAttempts { get; private set; }

    /// <summary>When the capture job should try next; null unless the capture is pending.</summary>
    public DateTimeOffset? NextCaptureAt { get; private set; }

    /// <summary>What the provider got for the hold: the same key on a retry returns the same hold, not a new one.</summary>
    public string IdempotencyKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static string AuthorizeKey(Guid rentalId) => $"{rentalId}:authorize";

    public static string ReleaseKey(Guid rentalId) => $"{rentalId}:release";

    public static string CaptureKey(Guid rentalId) => $"{rentalId}:capture";

    /// <summary>What to ask the provider for: never more than it holds (03: capture ≤ pre-authorization).</summary>
    public Money ToCapture => new(Math.Min(AmountMinor ?? 0, AuthorizedMinor ?? 0), Currency!);

    public static Payment Authorized(Guid rentalId, UserId userId, Money amount, string authorizationId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authorizationId);
        var payment = new Payment(PaymentId.New(), rentalId, userId, PaymentStatus.Authorized, now)
        {
            AuthorizedMinor = amount.Minor,
            Currency = amount.Currency,
            ProviderRef = authorizationId,
        };
        payment.Raise(new PaymentAuthorizedDomainEvent(rentalId, authorizationId, amount, now));
        return payment;
    }

    public static Payment Failed(Guid rentalId, UserId userId, string reason, Money? amount, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var payment = new Payment(PaymentId.New(), rentalId, userId, PaymentStatus.Failed, now)
        {
            AuthorizedMinor = amount?.Minor,
            Currency = amount?.Currency,
            FailureReason = reason,
        };
        payment.Raise(new PaymentAuthorizationFailedDomainEvent(rentalId, reason, now));
        return payment;
    }

    /// <summary>Only a held authorization can be released.</summary>
    public Result Release(DateTimeOffset now)
    {
        if (Status != PaymentStatus.Authorized)
        {
            return BillingErrors.InvalidPaymentTransition;
        }

        Status = PaymentStatus.Released;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>The ride ended: remember its price and let the capture job take the money.</summary>
    public Result RequestCapture(Money amount, Money tax, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Authorized || amount.Currency != Currency)
        {
            return BillingErrors.InvalidPaymentTransition;
        }

        Status = PaymentStatus.CapturePending;
        AmountMinor = amount.Minor;
        TaxMinor = tax.Minor;
        NextCaptureAt = now;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result ConfirmCapture(DateTimeOffset now) => FinishCapture(PaymentStatus.Captured, ToCapture.Minor, failureReason: null, now);

    public Result DeclineCapture(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return FinishCapture(PaymentStatus.CaptureFailed, capturedMinor: 0, reason, now);
    }

    /// <summary>The provider could not be reached: try again later, doubling the wait up to <paramref name="maxDelay"/>.</summary>
    public Result PostponeCapture(DateTimeOffset now, TimeSpan initialDelay, TimeSpan maxDelay)
    {
        if (Status != PaymentStatus.CapturePending)
        {
            return BillingErrors.InvalidPaymentTransition;
        }

        var delay = initialDelay * Math.Pow(2, Math.Min(CaptureAttempts, 30));
        CaptureAttempts++;
        NextCaptureAt = now + (delay < maxDelay ? delay : maxDelay);
        UpdatedAt = now;
        return Result.Success();
    }

    private Result FinishCapture(PaymentStatus status, long capturedMinor, string? failureReason, DateTimeOffset now)
    {
        if (Status != PaymentStatus.CapturePending)
        {
            return BillingErrors.InvalidPaymentTransition;
        }

        Status = status;
        CapturedMinor = capturedMinor;
        DebtMinor = AmountMinor!.Value - capturedMinor;
        FailureReason = failureReason;
        NextCaptureAt = null;
        UpdatedAt = now;
        return Result.Success();
    }
}
