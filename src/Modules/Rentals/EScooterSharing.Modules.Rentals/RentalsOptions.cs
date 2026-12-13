using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Rentals;

/// <summary>Bound from <c>Rentals</c> and validated at startup.</summary>
internal sealed class RentalsOptions
{
    public const string SectionName = "Rentals";

    /// <summary>How long the scooter has to confirm the unlock (§8.2, §9.2); also the unlock command's expiry.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan UnlockTimeout { get; set; }
}
