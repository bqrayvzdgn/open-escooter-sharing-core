using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>Bir aracı modüller arasında tanımlar (Rentals, Telemetry ve Zones hepsi bunu kullanır).</summary>
public readonly record struct VehicleId(Guid Value) : IStronglyTypedId<VehicleId>
{
    public static VehicleId From(Guid value) => new(value);

    public static VehicleId New() => new(Guid.CreateVersion7());
}
