using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>
/// Bir araç tipini tanımlar. Bölge kuralları (GBFS <c>vehicle_type_ids</c>) ve fiyat planları buna göre eşlenir.
/// </summary>
public readonly record struct VehicleTypeId(Guid Value) : IStronglyTypedId<VehicleTypeId>
{
    public static VehicleTypeId From(Guid value) => new(value);

    public static VehicleTypeId New() => new(Guid.CreateVersion7());
}
