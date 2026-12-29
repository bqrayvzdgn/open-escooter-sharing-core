using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Fleet.Seeding;

/// <summary>Geliştirme seed'i; <c>Fleet:Seed</c> bölümünden okunur ve açılışta doğrulanır.</summary>
internal sealed class FleetSeedOptions
{
    public const string SectionName = "Fleet:Seed";

    /// <summary>Varsayılan kapalı; yalnızca appsettings.Development.json açar (K16).</summary>
    public bool Enabled { get; set; }

    /// <summary>Üst sınır, dört haneli kod ekinin (<c>KDK-0001</c>) geçerli kalmasını sağlar.</summary>
    [Range(1, 9999)]
    public int VehicleCount { get; set; }

    /// <summary>Araca numaradan önce basılan kısım, ör. Kadıköy için <c>KDK</c>.</summary>
    [Required]
    [RegularExpression("^[A-Z]{1,8}$")]
    public string VehicleCodePrefix { get; set; } = string.Empty;

    /// <summary>Seed edilen araç tipinin GBFS <c>max_range_meters</c> değeri.</summary>
    [Range(1, 1_000_000)]
    public int MaxRangeM { get; set; }

    /// <summary>
    /// Simülatör konum bildirene kadar (Faz 2) seed her aracı haritaya kendisi koyar:
    /// <c>Vehicle.ReportLocation</c> çağırır, bu da aracı <c>available</c> yapar. Entegrasyon testleri, hâlâ
    /// <c>unknown</c> olan araçlar elde etmek için bunu kapatır.
    /// </summary>
    public bool PlaceVehicles { get; set; }

    /// <summary>Araçların dağıtıldığı alanın merkezi (WGS84).</summary>
    [Range(-90.0, 90.0)]
    public double CenterLat { get; set; }

    [Range(-180.0, 180.0)]
    public double CenterLon { get; set; }

    /// <summary>Alanın yarıçapı, metre cinsinden.</summary>
    [Range(1, 50_000)]
    public int SpreadM { get; set; }
}
