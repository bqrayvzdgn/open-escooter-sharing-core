using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>
/// Filoya bir araç katıldı. Telemetry bundan cihazın kimlik bilgilerini oluşturur, Rentals da aracı kendi okuma
/// modeline ekler. Şema yalnızca büyür: alan eklenebilir, asla silinmez ya da yeniden adlandırılmaz (bunun için V2 gerekir).
/// </summary>
public sealed record VehicleRegistered : IntegrationEvent
{
    public required Guid VehicleId { get; init; }

    public required Guid VehicleTypeId { get; init; }
}
