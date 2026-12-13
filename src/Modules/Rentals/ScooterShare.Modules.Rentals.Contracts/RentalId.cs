using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Rentals.Contracts;

/// <summary>Identifies a rental; also the <c>CorrelationId</c> of the device commands sent for it.</summary>
public readonly record struct RentalId(Guid Value) : IStronglyTypedId<RentalId>
{
    public static RentalId From(Guid value) => new(value);

    public static RentalId New() => new(Guid.CreateVersion7());
}
