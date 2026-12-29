using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;

namespace EScooterSharing.Modules.Fleet;

/// <summary>
/// <see cref="IFleetAllocationApi"/>'nin <c>fleet.vehicle_allocations</c> üzerindeki uygulaması. Her yazma, çağıranın
/// transaction'ına gider; burada hiçbir şey commit edilmez. Aracın MDS durumu aynı yazmada tahsisi izler, böylece
/// ikisi birbirinden ayrışamaz: <c>reserved</c>, <c>on_trip</c> ve tekrar <c>available</c>; her biri durum geçmişine
/// yazılır ve <c>VehicleStateChanged</c> ile duyurulur.
/// </summary>
internal sealed partial class FleetAllocationApi(
    FleetDbContext db,
    IOptions<FleetRentabilityOptions> options,
    TimeProvider timeProvider,
    ILogger<FleetAllocationApi> logger)
    : IFleetAllocationApi
{
    private const string Source = "allocation";

    public async Task<AllocationResult> AllocateAsync(
        VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        await db.JoinTransactionAsync(transaction, cancellationToken);

        var vehicle = await LockVehicleAsync(vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return AllocationResult.VehicleNotFound;
        }

        var holder = await OpenAllocationAsync(vehicleId, cancellationToken);
        if (holder is not null)
        {
            return holder.IsHeldBy(owner) ? AllocationResult.AlreadyHeld : AllocationResult.HeldByAnother;
        }

        var now = timeProvider.GetUtcNow();
        if (!Rentability.IsRentable(VehicleReadiness.Of(vehicle), isAllocated: false, options.Value.MinBatteryPct)
            || vehicle.Apply(VehicleEventType.ReservationStart, now, Source, owner.Id).IsFailure)
        {
            return AllocationResult.NotRentable;
        }

        db.VehicleAllocations.Add(VehicleAllocation.Create(vehicleId, owner, now));
        await SaveAsync(cancellationToken);
        return AllocationResult.Allocated;
    }

    public async Task<bool> StartTripAsync(
        VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        await db.JoinTransactionAsync(transaction, cancellationToken);

        var vehicle = await LockVehicleAsync(vehicleId, cancellationToken);
        var allocation = await OpenAllocationAsync(vehicleId, cancellationToken);
        if (vehicle is null || allocation is null || !allocation.IsHeldBy(owner))
        {
            return false;
        }

        if (allocation.Phase == AllocationPhase.OnTrip)
        {
            return true;
        }

        allocation.StartTrip();
        Move(vehicle, VehicleEventType.TripStart, timeProvider.GetUtcNow(), owner);
        await SaveAsync(cancellationToken);
        return true;
    }

    public async Task ReleaseAsync(
        VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        await db.JoinTransactionAsync(transaction, cancellationToken);

        var vehicle = await LockVehicleAsync(vehicleId, cancellationToken);
        var allocation = await OpenAllocationAsync(vehicleId, cancellationToken);
        if (vehicle is null || allocation is null || !allocation.IsHeldBy(owner))
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var eventType = allocation.Phase == AllocationPhase.OnTrip ? VehicleEventType.TripEnd : VehicleEventType.ReservationCancel;
        allocation.Release(now);
        Move(vehicle, eventType, now, owner);
        await SaveAsync(cancellationToken);
    }

    /// <summary>
    /// <c>FOR UPDATE</c>: bu aracı isteyen başka herkes (başka bir sürücü, bir konum raporu) çağıranın transaction'ı
    /// bitene kadar bekler; böylece burada kontrol edilen şey commit anında hâlâ doğrudur. PostgreSQL'in varsayılan
    /// READ COMMITTED seviyesinde, kilitten sonraki sorgular kilidi önceki tutanın commit ettiklerini görür. Her komut
    /// önce bu kilidi alır, bu yüzden ikisi tek bir araç üzerinde deadlock'a giremez.
    /// </summary>
    private async Task<Vehicle?> LockVehicleAsync(VehicleId vehicleId, CancellationToken cancellationToken) =>
        (await db.Vehicles
            .FromSql($"SELECT *, xmin FROM fleet.vehicles WHERE id = {vehicleId.Value} FOR UPDATE")
            .ToListAsync(cancellationToken))
        .SingleOrDefault();

    private Task<VehicleAllocation?> OpenAllocationAsync(VehicleId vehicleId, CancellationToken cancellationToken) =>
        db.VehicleAllocations.SingleOrDefaultAsync(a => a.VehicleId == vehicleId && a.ReleasedAt == null, cancellationToken);

    /// <summary>
    /// Asıl doğru olan tahsistir ve durum makinesinde böyle bir adım olmasa bile (ör. bağlantısı kopmuş bir araç)
    /// yazılmalıdır: ret loglanır, durum olduğu gibi kalır.
    /// </summary>
    private void Move(Vehicle vehicle, VehicleEventType eventType, DateTimeOffset at, AllocationOwner owner)
    {
        if (vehicle.Apply(eventType, at, Source, owner.Id).IsFailure)
        {
            LogRefused(logger, vehicle.Id.Value, vehicle.State, eventType);
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);

        // Hiçbir şey takipte kalmaz: çağıran hâlâ geri alabilir; takipteki bir kopya o zaman hiç olmamış bir şeyi iddia ederdi.
        db.ChangeTracker.Clear();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vehicle {VehicleId} is {State}; {EventType} changes its allocation but not its state")]
    private static partial void LogRefused(ILogger logger, Guid vehicleId, VehicleState state, VehicleEventType eventType);
}
