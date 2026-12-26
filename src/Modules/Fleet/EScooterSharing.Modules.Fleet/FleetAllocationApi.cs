using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;

namespace EScooterSharing.Modules.Fleet;

/// <summary>
/// <see cref="IFleetAllocationApi"/> on <c>fleet.vehicle_allocations</c>. Every write goes into the caller's
/// transaction; nothing here commits.
/// </summary>
internal sealed class FleetAllocationApi(FleetDbContext db, IOptions<FleetRentabilityOptions> options, TimeProvider timeProvider)
    : IFleetAllocationApi
{
    public async Task<AllocationResult> AllocateAsync(
        VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        await db.JoinTransactionAsync(transaction, cancellationToken);

        // FOR UPDATE: whoever else wants this vehicle (another rider, a position report) waits until the caller's
        // transaction ends, so what is checked here is still true when the allocation commits. Under PostgreSQL's
        // default READ COMMITTED, the queries after the lock see what the previous holder of the lock committed.
        //
        // Only plain columns are read back: this is the caller's connection, and the caller has not set it up for
        // PostGIS types, so loading the whole vehicle (with its position) would fail.
        var vehicle = (await db.Vehicles
                .FromSql($"SELECT *, xmin FROM fleet.vehicles WHERE id = {vehicleId.Value} FOR UPDATE")
                .Select(v => new VehicleReadiness(v.ServiceStatus, v.IsLocked, v.BatteryPct, v.LastLocation != null))
                .ToListAsync(cancellationToken))
            .SingleOrDefault();
        if (vehicle is null)
        {
            return AllocationResult.VehicleNotFound;
        }

        var holder = await db.VehicleAllocations.AsNoTracking()
            .SingleOrDefaultAsync(a => a.VehicleId == vehicleId && a.ReleasedAt == null, cancellationToken);
        if (holder is not null)
        {
            return holder.OwnerKind == owner.Kind && holder.OwnerId == owner.Id
                ? AllocationResult.AlreadyHeld
                : AllocationResult.HeldByAnother;
        }

        if (!Rentability.IsRentable(vehicle, isAllocated: false, options.Value.MinBatteryPct))
        {
            return AllocationResult.NotRentable;
        }

        var allocation = VehicleAllocation.Create(vehicleId, owner, timeProvider.GetUtcNow());
        db.VehicleAllocations.Add(allocation);
        await db.SaveChangesAsync(cancellationToken);

        // Not kept tracked: the caller may still roll back, and a tracked copy would then claim a row that never was.
        db.Entry(allocation).State = EntityState.Detached;
        return AllocationResult.Allocated;
    }

    public async Task<bool> StartTripAsync(
        VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        await db.JoinTransactionAsync(transaction, cancellationToken);

        var updated = await OpenAllocationOf(vehicleId, owner)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Phase, AllocationPhase.OnTrip), cancellationToken);
        return updated > 0;
    }

    public async Task ReleaseAsync(
        VehicleId vehicleId, AllocationOwner owner, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        await db.JoinTransactionAsync(transaction, cancellationToken);

        DateTimeOffset? now = timeProvider.GetUtcNow();
        await OpenAllocationOf(vehicleId, owner)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.ReleasedAt, now), cancellationToken);
    }

    private IQueryable<VehicleAllocation> OpenAllocationOf(VehicleId vehicleId, AllocationOwner owner) =>
        db.VehicleAllocations.Where(a =>
            a.VehicleId == vehicleId && a.OwnerKind == owner.Kind && a.OwnerId == owner.Id && a.ReleasedAt == null);
}
