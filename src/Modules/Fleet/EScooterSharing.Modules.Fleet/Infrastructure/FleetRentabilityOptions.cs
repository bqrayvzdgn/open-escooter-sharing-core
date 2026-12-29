using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <summary>Kiralanabilirlik kuralının eşikleri; <c>Fleet:Rentability</c> bölümünden okunur, açılışta doğrulanır.</summary>
internal sealed class FleetRentabilityOptions
{
    public const string SectionName = "Fleet:Rentability";

    /// <summary>Bataryası bu seviyenin altındaki araç sürücüye verilmez.</summary>
    [Range(1, 100)]
    public int MinBatteryPct { get; set; }
}
