using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary><c>GET /vehicles/nearby</c> sınırları; <c>Fleet:Geo</c> bölümünden okunur, açılışta doğrulanır.</summary>
internal sealed class FleetGeoOptions
{
    public const string SectionName = "Fleet:Geo";

    /// <summary>Çağıran yarıçap göndermezse kullanılır; ARCHITECTURE.md §12 500 m kullanır.</summary>
    [Range(1, 50_000)]
    public int DefaultRadiusM { get; set; }

    /// <summary>Daha büyük bir yarıçap 400 ile reddedilir; böylece tek bir istek tüm şehri listeleyemez.</summary>
    [Range(1, 50_000)]
    public int MaxRadiusM { get; set; }

    /// <summary>Cevapta en fazla bu kadar araç olur, en yakın olanlar.</summary>
    [Range(1, 1_000)]
    public int MaxResults { get; set; }
}
