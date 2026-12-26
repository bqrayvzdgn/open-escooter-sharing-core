using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <summary>Thresholds of the rentability rule; bound from <c>Fleet:Rentability</c> and validated at startup.</summary>
internal sealed class FleetRentabilityOptions
{
    public const string SectionName = "Fleet:Rentability";

    /// <summary>A vehicle below this battery level is not handed to a rider.</summary>
    [Range(1, 100)]
    public int MinBatteryPct { get; set; }
}
