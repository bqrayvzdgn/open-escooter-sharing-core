namespace EScooterSharing.Modules.Rentals.Domain;

/// <summary>The rental lifecycle of ARCHITECTURE.md §8.1. Stored and serialized in snake_case.</summary>
internal enum RentalStatus
{
    /// <summary>Stored; waiting for Billing's pre-authorization.</summary>
    PaymentPending,

    /// <summary>Held for the rider without a ride yet (reserve mode, 4.5).</summary>
    Reserved,

    /// <summary>Payment held; the unlock command is on its way to the scooter.</summary>
    UnlockPending,

    Active,
    Ending,
    Completed,

    /// <summary>Ended before the vehicle was unlocked (payment failed, reservation dropped).</summary>
    Cancelled,

    /// <summary>The scooter did not unlock (no ack in time, or it refused).</summary>
    UnlockFailed,
}

internal enum RentalMode
{
    /// <summary>Unlock as soon as the payment is held (the only mode before 4.5).</summary>
    Instant,

    Reserve,
}

internal static class RentalStatuses
{
    /// <summary>
    /// The "open" states (§8.1): a vehicle and a user may each be in at most one open rental. The partial unique
    /// indexes are generated from this list (<c>RentalConfiguration.OpenStatusFilter</c>), so the two cannot drift.
    /// </summary>
    public static readonly IReadOnlySet<RentalStatus> Open = new HashSet<RentalStatus>
    {
        RentalStatus.PaymentPending,
        RentalStatus.Reserved,
        RentalStatus.UnlockPending,
        RentalStatus.Active,
        RentalStatus.Ending,
    };
}
