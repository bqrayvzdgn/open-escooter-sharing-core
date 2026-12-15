using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure.Geo;

namespace EScooterSharing.Modules.Fleet.Features.GetNearbyVehicles;

internal sealed record GetNearbyVehiclesQuery(double Lat, double Lon, int? RadiusM, Guid? VehicleTypeId);

internal sealed record NearbyVehicleResponse(
    Guid Id,
    string Code,
    Guid VehicleTypeId,
    double Lat,
    double Lon,
    int DistanceM,
    int? BatteryPct);

internal sealed record NearbyVehiclesResponse(IReadOnlyList<NearbyVehicleResponse> Vehicles);

/// <summary>Answers from PostGIS, which reads the source of truth, so a state change shows up immediately (ADR-008).</summary>
internal sealed class GetNearbyVehiclesHandler(
    PostGisNearbyVehicles postGis,
    IOptions<FleetGeoOptions> options)
{
    public async Task<Result<NearbyVehiclesResponse>> HandleAsync(GetNearbyVehiclesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = options.Value;

        if (!GeoPoint.IsValid(query.Lat, query.Lon))
        {
            return FleetErrors.InvalidCoordinates;
        }

        var radiusM = query.RadiusM ?? settings.DefaultRadiusM;
        if (radiusM <= 0 || radiusM > settings.MaxRadiusM)
        {
            return FleetErrors.InvalidSearchRadius;
        }

        var center = new GeoPoint(query.Lat, query.Lon);
        VehicleTypeId? typeId = query.VehicleTypeId is { } id ? new VehicleTypeId(id) : null;

        var vehicles = await postGis.SearchAsync(center, radiusM, typeId, settings.MaxResults, cancellationToken);

        return new NearbyVehiclesResponse(vehicles.Select(v => new NearbyVehicleResponse(
            v.VehicleId.Value,
            v.Code,
            v.VehicleTypeId.Value,
            v.Location.Lat,
            v.Location.Lon,
            (int)Math.Round(v.DistanceM, MidpointRounding.AwayFromZero),
            v.BatteryPct)).ToList());
    }
}
