using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>Diğer modüllerin Fleet'e senkron sorabileceği salt okunur sorular (ARCHITECTURE.md §7.2).</summary>
public interface IFleetModuleApi
{
    /// <summary>Aracın Fleet'in şu an bildiği hâli; böyle bir araç yoksa null.</summary>
    Task<VehicleSnapshot?> GetVehicleAsync(VehicleId id, CancellationToken cancellationToken);
}

/// <summary>Tek bir aracın okunmuş hâli. Bir söz değil: durum bir an sonra değişebilir (§9.1).</summary>
/// <param name="State">snake_case yazılmış MDS araç durumu, ör. <c>available</c>, <c>on_trip</c>.</param>
/// <param name="IsAvailable">Şu an kiralanabilir: kimsede değil, hizmette, kilitli, şarjı yeterli ve konumu biliniyor.</param>
/// <param name="LastLocation">Cihaz bir konum bildirene kadar null.</param>
/// <param name="IsLocked">Cihazın son bildirdiği kilit durumu; bildirene kadar null.</param>
/// <param name="AccuracyM"><paramref name="LastLocation"/> için metre cinsinden GPS doğruluk yarıçapı; bilinmiyorsa null.</param>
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
