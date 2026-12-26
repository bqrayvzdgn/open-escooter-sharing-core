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
/// <see cref="IFleetAllocationApi"/> on <c>fleet.vehicle_allocations</c>. Every write goes into the caller's
/// transaction; nothing here commits. The vehicle's MDS state follows the allocation in the same write, so the two
/// cannot drift apart: <c>reserved</c>, <c>on_trip</c> and back to <c>available</c>, each in the state history and
/// announced by <c>VehicleStateChanged</c>.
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
    /// <c>FOR UPDATE</c>: whoever else wants this vehicle (another rider, a position report) waits until the caller's
    /// transaction ends, so what is checked here is still true when it commits. Under PostgreSQL's default
    /// READ COMMITTED, the queries after the lock see what the previous holder of the lock committed. Every command
    /// takes this lock first, so two of them cannot deadlock on one vehicle.
    /// </summary>
    private async Task<Vehicle?> LockVehicleAsync(VehicleId vehicleId, CancellationToken cancellationToken) =>
        (await db.Vehicles
            .FromSql($"SELECT *, xmin FROM fleet.vehicles WHERE id = {vehicleId.Value} FOR UPDATE")
            .ToListAsync(cancellationToken))
        .SingleOrDefault();

    private Task<VehicleAllocation?> OpenAllocationAsync(VehicleId vehicleId, CancellationToken cancellationToken) =>
        db.VehicleAllocations.SingleOrDefaultAsync(a => a.VehicleId == vehicleId && a.ReleasedAt == null, cancellationToken);

    /// <summary>
    /// The allocation is the truth and must be written even if the state machine has no such step (a vehicle that lost
    /// its connection, say): the refusal is logged and the state stays.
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

        // Nothing stays tracked: the caller may still roll back, and a tracked copy would then claim what never was.
        db.ChangeTracker.Clear();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vehicle {VehicleId} is {State}; {EventType} changes its allocation but not its state")]
    private static partial void LogRefused(ILogger logger, Guid vehicleId, VehicleState state, VehicleEventType eventType);
}
