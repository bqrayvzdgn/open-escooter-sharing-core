using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;

namespace EScooterSharing.Modules.Fleet;

/// <summary>
/// Reads straight from <c>fleet.vehicles</c>: the vehicle state lives only there (Redis holds positions of available
/// vehicles, not states), so this is the one place a correct answer can come from (K29).
/// </summary>
internal sealed class FleetModuleApi(FleetDbContext db, IOptions<FleetRentabilityOptions> rentability) : IFleetModuleApi
{
    public async Task<VehicleSnapshot?> GetVehicleAsync(VehicleId id, CancellationToken cancellationToken)
    {
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id, cancellationToken);
        return vehicle is null
            ? null
            : new VehicleSnapshot(
                vehicle.Id,
                vehicle.VehicleTypeId,
                vehicle.Code,
                JsonNamingPolicy.SnakeCaseLower.ConvertName(vehicle.State.ToString()),
                Rentability.IsOffered(vehicle.State, VehicleReadiness.Of(vehicle), rentability.Value.MinBatteryPct),
                vehicle.LastLocation,
                vehicle.LastSeenAt,
                vehicle.IsLocked,
                vehicle.LastAccuracyM);
    }
}
