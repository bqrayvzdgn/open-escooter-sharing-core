using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary>Geo index'in müsait bir araç hakkında sakladıkları.</summary>
internal sealed record VehicleGeoEntry(VehicleId VehicleId, VehicleTypeId VehicleTypeId, string Code, int? BatteryPct, GeoPoint Location);

/// <summary>Tek bir arama sonucu, en yakın önce; <see cref="DistanceM"/> arama merkezinden ölçülür.</summary>
internal sealed record NearbyVehicle(VehicleId VehicleId, VehicleTypeId VehicleTypeId, string Code, int? BatteryPct, GeoPoint Location, double DistanceM);
