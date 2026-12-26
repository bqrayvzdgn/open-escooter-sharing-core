using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// Copies what PostgreSQL says about vehicles into <see cref="FleetGeoIndex"/>. It always reads the current row and
/// never trusts an event's payload, so events that arrive twice or out of order still leave Redis matching the
/// database.
/// </summary>
internal sealed class VehicleGeoProjection(FleetDbContext db, FleetGeoIndex index, IOptions<FleetRentabilityOptions> rentability)
{
    /// <summary>On the map if the vehicle can be rented right now, off the map otherwise.</summary>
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

    /// <summary>Rebuilds the whole index from the database.</summary>
    public async Task<int> RebuildAsync(CancellationToken cancellationToken)
    {
        var minBatteryPct = rentability.Value.MinBatteryPct;
        var rows = await db.Vehicles.AsNoTracking()
            // Rentability.IsOffered, as SQL.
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
