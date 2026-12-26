namespace EScooterSharing.Modules.Rentals.Domain;

/// <summary>
/// One line of the rental's audit trail (<c>rental_events</c>, ARCHITECTURE.md §10): every state change and every
/// compensation, so "what happened to this rental?" can be answered from the database alone.
/// </summary>
internal sealed class RentalEvent
{
    public const int MaxTypeLength = 40;

    private RentalEvent()
    {
        Type = string.Empty;
        Payload = string.Empty;
    }

    public RentalEvent(string type, string payload, DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7();
        Type = type;
        Payload = payload;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }

    /// <summary>One of <see cref="RentalEventTypes"/>.</summary>
    public string Type { get; private set; }

    /// <summary>JSON with the details of the change (jsonb).</summary>
    public string Payload { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }
}

internal static class RentalEventTypes
{
    public const string Requested = "requested";
    public const string PaymentConfirmed = "payment_confirmed";
    public const string PaymentCancelled = "payment_cancelled";
    public const string UnlockConfirmed = "unlock_confirmed";
    public const string UnlockFailed = "unlock_failed";
    public const string LateUnlockCompensated = "late_unlock_compensated";
    public const string EndRequested = "end_requested";
    public const string Completed = "completed";
    public const string LockConfirmedLate = "lock_confirmed_late";
}
