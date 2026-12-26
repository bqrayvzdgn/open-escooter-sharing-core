using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>Read-only questions other modules may ask Fleet synchronously (ARCHITECTURE.md §7.2).</summary>
public interface IFleetModuleApi
{
    /// <summary>The vehicle as Fleet knows it right now, or null if there is no such vehicle.</summary>
    Task<VehicleSnapshot?> GetVehicleAsync(VehicleId id, CancellationToken cancellationToken);
}

/// <summary>A read of one vehicle. Not a promise: the state may change a moment later (§9.1).</summary>
/// <param name="State">The MDS vehicle state in snake_case, e.g. <c>available</c>, <c>on_trip</c>.</param>
/// <param name="IsAvailable">Rentable right now: not held, in service, locked, charged enough and at a known location.</param>
/// <param name="LastLocation">Null until the device has reported a position.</param>
/// <param name="IsLocked">The lock as the device last reported it; null until it has.</param>
/// <param name="AccuracyM">GPS accuracy radius of <paramref name="LastLocation"/> in metres; null if unknown.</param>
public sealed record VehicleSnapshot(
    VehicleId Id,
    VehicleTypeId VehicleTypeId,
    string Code,
    string State,
    bool IsAvailable,
    GeoPoint? LastLocation,
    DateTimeOffset? LastSeenAt,
    bool? IsLocked,
    double? AccuracyM);
