using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Seeding;

/// <summary>
/// Seed araçları için belirlenimci konum ve batarya seviyeleri: aynı araç numarası her zaman aynı noktaya düşer;
/// yeniden başlatma ya da ikinci bir instance aynı haritayı üretir ve testler bunu önceden bilebilir.
/// </summary>
internal static class SeedLayout
{
    /// <summary>Radyan cinsinden altın açı: ardışık noktalar asla aynı hizaya gelmez, daire eşit dolar.</summary>
    private static readonly double GoldenAngle = Math.PI * (3 - Math.Sqrt(5));

    /// <summary>Bir enlem derecesinin metre karşılığı; demo verisini birkaç kilometreye yaymak için yeterince doğru.</summary>
    private const double MetresPerDegreeLat = 111_320;

    private const int MinBatteryPct = 40;
    private const int BatteryPctSpan = 61;
    private const int BatteryStep = 37;

    /// <summary>
    /// <paramref name="center"/> merkezli, <paramref name="spreadM"/> yarıçaplı daire içindeki "ayçiçeği" spiralinde
    /// <paramref name="count"/> noktanın <paramref name="number"/>'ıncısı (1'den başlar).
    /// </summary>
    public static GeoPoint Spread(GeoPoint center, int spreadM, int number, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, number);

        var distanceM = spreadM * Math.Sqrt((number - 0.5) / count);
        var angle = number * GoldenAngle;
        var northM = distanceM * Math.Cos(angle);
        var eastM = distanceM * Math.Sin(angle);

        // Bir boylam derecesi kutuplara doğru cos(enlem) oranında kısalır.
        var lat = center.Lat + (northM / MetresPerDegreeLat);
        var lon = center.Lon + (eastM / (MetresPerDegreeLat * Math.Cos(center.Lat * Math.PI / 180)));
        return new GeoPoint(lat, lon);
    }

    /// <summary>40 ile 100 yüzde arasında, çeşitli ama tekrarlanabilir bir şarj seviyesi.</summary>
    public static int Battery(int number) => MinBatteryPct + (number * BatteryStep % BatteryPctSpan);
}
