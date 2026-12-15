using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary>One search hit, closest first; <see cref="DistanceM"/> is measured from the search centre.</summary>
internal sealed record NearbyVehicle(VehicleId VehicleId, VehicleTypeId VehicleTypeId, string Code, int? BatteryPct, GeoPoint Location, double DistanceM);
