using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// PostgreSQL'in araçlar hakkında söylediğini <see cref="FleetGeoIndex"/>'e kopyalar. Her zaman güncel satırı okur,
/// event'in içeriğine asla güvenmez; böylece iki kez ya da sırasız gelen event'ler Redis'i yine veritabanıyla
/// eşleşir hâlde bırakır.
/// </summary>
internal sealed class VehicleGeoProjection(FleetDbContext db, FleetGeoIndex index, IOptions<FleetRentabilityOptions> rentability)
{
    /// <summary>Araç şu an kiralanabiliyorsa haritaya koyar, değilse haritadan çıkarır.</summary>
    public async Task ProjectAsync(VehicleId vehicleId, CancellationToken cancellationToken)
    {
        var row = await db.Vehicles.AsNoTracking()
            .Where(v => v.Id == vehicleId)
            .Select(v => new { v.Id, v.VehicleTypeId, v.Code, v.State, v.ServiceStatus, v.IsLocked, v.BatteryPct, v.LastLocation })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return;
        }

        var readiness = new VehicleReadiness(row.ServiceStatus, row.IsLocked, row.BatteryPct, row.LastLocation is not null);
        if (row.LastLocation is { } location && Rentability.IsOffered(row.State, readiness, rentability.Value.MinBatteryPct))
        {
            await index.AddAsync(new VehicleGeoEntry(row.Id, row.VehicleTypeId, row.Code, row.BatteryPct, location), cancellationToken);
        }
        else
        {
            await index.RemoveAsync(row.Id, row.VehicleTypeId, cancellationToken);
        }
    }

    /// <summary>Tüm index'i veritabanından yeniden kurar.</summary>
    public async Task<int> RebuildAsync(CancellationToken cancellationToken)
    {
        var minBatteryPct = rentability.Value.MinBatteryPct;
        var rows = await db.Vehicles.AsNoTracking()
            // Rentability.IsOffered kuralının SQL hâli.
            .Where(v => v.State == VehicleState.Available
                && v.ServiceStatus == ServiceStatus.InService
                && v.IsLocked != false
                && v.BatteryPct >= minBatteryPct
                && v.LastLocation != null)
            .Select(v => new { v.Id, v.VehicleTypeId, v.Code, v.BatteryPct, v.LastLocation })
            .ToListAsync(cancellationToken);

        var entries = rows.Select(r => new VehicleGeoEntry(r.Id, r.VehicleTypeId, r.Code, r.BatteryPct, r.LastLocation!.Value)).ToList();
        await index.RebuildAsync(entries, cancellationToken);
        return entries.Count;
    }
}
