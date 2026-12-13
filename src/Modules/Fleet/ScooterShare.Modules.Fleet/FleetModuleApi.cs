using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ScooterShare.Modules.Fleet.Contracts;
using ScooterShare.Modules.Fleet.Domain;
using ScooterShare.Modules.Fleet.Infrastructure;

namespace ScooterShare.Modules.Fleet;

/// <summary>
/// Reads straight from <c>fleet.vehicles</c>: the vehicle state lives only there (Redis holds positions of available
/// vehicles, not states), so this is the one place a correct answer can come from (K29).
/// </summary>
internal sealed class FleetModuleApi(FleetDbContext db) : IFleetModuleApi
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
                vehicle.State == VehicleState.Available,
                vehicle.LastLocation,
                vehicle.LastSeenAt);
    }
}
