using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Infrastructure.Geo;

namespace EScooterSharing.Modules.Fleet.Features.GetNearbyVehicles;

/// <summary>
/// <see cref="FleetGeoIndex.SearchAsync"/> ile aynı arama, PostgreSQL tarafından cevaplanır. Yalnızca Redis'e
/// ulaşılamadığında kullanılır: daha yavaştır ama doğruluk kaynağını okuduğu için her zaman doğrudur.
/// </summary>
/// <remarks>
/// Burada kullanılan PostGIS fonksiyonları:
/// <list type="bullet">
/// <item><c>ST_MakePoint(lon, lat)</c> bir nokta oluşturur (önce boylam); <c>ST_SetSRID(..., 4326)</c> bunun bir
/// GPS koordinatı olduğunu söyler.</item>
/// <item><c>::geography</c> düz düzlem hesabından yeryüzü hesabına geçer, böylece mesafeler metre cinsindendir.</item>
/// <item><c>ST_DWithin(a, b, metres)</c> "yarıçap içinde mi" filtresidir; AddVehicleLocation migration'ındaki
/// kısmi GiST index'i <c>ix_vehicles_available_location</c>'ı kullanabilir.</item>
/// <item><c>ST_Distance</c> sıralamada kullanılan mesafeyi verir; <c>ST_Y</c>/<c>ST_X</c> enlem ve boylamı geri okur.</item>
/// </list>
/// Sorgu bir interpolated string'dir, ama EF her <c>{value}</c> ifadesini SQL parametresine çevirir: string
/// birleştirme yok, SQL injection yok.
/// </remarks>
internal sealed class PostGisNearbyVehicles(FleetDbContext db, IOptions<FleetRentabilityOptions> rentability)
{
    // Aşağıdaki koşullarla birlikte bu, Rentability.IsOffered kuralının SQL hâlidir.
    private const string AvailableState = "available";
    private const string InService = "in_service";

    public async Task<IReadOnlyList<NearbyVehicle>> SearchAsync(
        GeoPoint center, int radiusM, VehicleTypeId? typeId, int maxResults, CancellationToken cancellationToken)
    {
        Guid? typeFilter = typeId?.Value;
        var minBatteryPct = rentability.Value.MinBatteryPct;
        var rows = await db.Database.SqlQuery<NearbyVehicleRow>($"""
            SELECT v.id AS vehicle_id,
                   v.vehicle_type_id,
                   v.code,
                   v.battery_pct,
                   ST_Y(v.last_location) AS lat,
                   ST_X(v.last_location) AS lon,
                   ST_Distance(v.last_location::geography, c.point) AS distance_m
            FROM fleet.vehicles v
            CROSS JOIN (SELECT ST_SetSRID(ST_MakePoint({center.Lon}, {center.Lat}), 4326)::geography AS point) c
            WHERE v.vehicle_state = {AvailableState}
              AND v.service_status = {InService}
              AND v.is_locked IS DISTINCT FROM FALSE
              AND v.battery_pct >= {minBatteryPct}
              AND v.last_location IS NOT NULL
              AND ST_DWithin(v.last_location::geography, c.point, {(double)radiusM})
              AND ({typeFilter}::uuid IS NULL OR v.vehicle_type_id = {typeFilter})
            ORDER BY distance_m
            LIMIT {maxResults}
            """).ToListAsync(cancellationToken);

        return rows.Select(r => new NearbyVehicle(
            new VehicleId(r.VehicleId),
            new VehicleTypeId(r.VehicleTypeId),
            r.Code,
            r.BatteryPct,
            new GeoPoint(r.Lat, r.Lon),
            r.DistanceM)).ToList();
    }

    /// <summary>Sütun adları, modülün DbContext'indeki snake_case kuralını izler.</summary>
    internal sealed record NearbyVehicleRow(Guid VehicleId, Guid VehicleTypeId, string Code, int? BatteryPct, double Lat, double Lon, double DistanceM);
}
