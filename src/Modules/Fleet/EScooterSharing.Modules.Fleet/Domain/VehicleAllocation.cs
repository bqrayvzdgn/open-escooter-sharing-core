using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Fleet.Contracts;

namespace EScooterSharing.Modules.Fleet.Domain;

internal readonly record struct VehicleAllocationId(Guid Value) : IStronglyTypedId<VehicleAllocationId>
{
    public static VehicleAllocationId New() => new(Guid.CreateVersion7());

    public static VehicleAllocationId From(Guid value) => new(value);
}

/// <summary>Bir kiralamanın tahsis aşaması: araç kilidi açılana kadar <see cref="Reserved"/>.</summary>
internal enum AllocationPhase
{
    Reserved,
    OnTrip,
}

/// <summary>
/// Bir aracı kimin, ne zamandan beri tuttuğu. Bir aracın en fazla bir açık tahsisi olur (kısmi unique index bunu sağlar);
/// bırakılan satırlar, aracın kimde olduğunun kaydı olarak kalır.
/// </summary>
internal sealed class VehicleAllocation : Entity<VehicleAllocationId>
{
    private VehicleAllocation(
        VehicleAllocationId id, VehicleId vehicleId, AllocationOwnerKind ownerKind, Guid ownerId, AllocationPhase phase, DateTimeOffset allocatedAt)
        : base(id)
    {
        VehicleId = vehicleId;
        OwnerKind = ownerKind;
        OwnerId = ownerId;
        Phase = phase;
        AllocatedAt = allocatedAt;
    }

    public VehicleId VehicleId { get; private set; }

    public AllocationOwnerKind OwnerKind { get; private set; }

    public Guid OwnerId { get; private set; }

    public AllocationPhase Phase { get; private set; }

    public DateTimeOffset AllocatedAt { get; private set; }

    /// <summary>Sahip aracı hâlâ tuttuğu sürece <c>null</c>.</summary>
    public DateTimeOffset? ReleasedAt { get; private set; }

    public static VehicleAllocation Create(VehicleId vehicleId, AllocationOwner owner, DateTimeOffset now) =>
        new(VehicleAllocationId.New(), vehicleId, owner.Kind, owner.Id, AllocationPhase.Reserved, now);

    public bool IsHeldBy(AllocationOwner owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return OwnerKind == owner.Kind && OwnerId == owner.Id;
    }

    public void StartTrip() => Phase = AllocationPhase.OnTrip;

    public void Release(DateTimeOffset now) => ReleasedAt = now;
}
