namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>
/// The parts of a vehicle that rentability depends on. The position itself is left out: it does not matter which, only
/// that there is one.
/// </summary>
internal sealed record VehicleReadiness(ServiceStatus ServiceStatus, bool? IsLocked, int? BatteryPct, bool HasLocation)
{
    public static VehicleReadiness Of(Vehicle vehicle)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        return new(vehicle.ServiceStatus, vehicle.IsLocked, vehicle.BatteryPct, vehicle.LastLocation is not null);
    }
}

/// <summary>
/// Whether a vehicle may be handed to a rider (03 §3.1): in service, not allocated, locked, charged enough and at a
/// known location. Zone rules are checked by Rentals when a ride starts. Connection tracking is not in the MVP, so
/// every vehicle counts as online.
/// </summary>
internal static class Rentability
{
    public static bool IsRentable(VehicleReadiness vehicle, bool isAllocated, int minBatteryPct)
    {
        ArgumentNullException.ThrowIfNull(vehicle);

        // IsLocked is null until a device has reported (seeded vehicles): only a reported "unlocked" blocks.
        return !isAllocated
            && vehicle.ServiceStatus == ServiceStatus.InService
            && vehicle.IsLocked != false
            && vehicle.BatteryPct >= minBatteryPct
            && vehicle.HasLocation;
    }
}
