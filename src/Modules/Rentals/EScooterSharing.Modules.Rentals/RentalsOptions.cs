using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Rentals;

/// <summary>Bound from <c>Rentals</c> and validated at startup.</summary>
internal sealed class RentalsOptions
{
    public const string SectionName = "Rentals";

    /// <summary>How long the scooter has to confirm the unlock (§8.2, §9.2); also the unlock command's expiry.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan UnlockTimeout { get; set; }

    /// <summary>How often <c>UnlockTimeoutSweeper</c> looks for rentals past their unlock deadline (§9.2.4).</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:01:00")]
    public TimeSpan UnlockSweepInterval { get; set; }

    /// <summary>At most this many rentals are failed per sweep (<c>LIMIT</c>); the rest wait for the next one.</summary>
    [Range(1, 1000)]
    public int UnlockSweepBatchSize { get; set; }

    /// <summary>Expiry of the compensating <c>lock</c> sent after a late unlock ack (§9.2.6).</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan CompensationLockTimeout { get; set; }
}
