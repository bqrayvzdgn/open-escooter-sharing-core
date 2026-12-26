using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Seeding;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Fleet.IntegrationTests;

/// <summary>
/// ADR-006 on real PostgreSQL: one open allocation per vehicle, written in the caller's transaction. The "caller" here
/// is a plain connection, standing in for another module's <c>DbContext</c>.
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class VehicleAllocationTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "fleet");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _reset.ResetAsync(Ct);
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Allocate_WhenFiftyRidersRaceForOneVehicle_ExactlyOneWins()
    {
        // Arrange
        var vehicleId = await RentableVehicleAsync();
        using var start = new SemaphoreSlim(0);

        // Act: every rider has its own connection and transaction, as 50 requests would
        var riders = Enumerable.Range(0, 50).Select(async _ =>
        {
            await start.WaitAsync(Ct);
            return await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct));
        }).ToArray();
        start.Release(50);
        var results = await Task.WhenAll(riders);

        // Assert
        results.Count(r => r == AllocationResult.Allocated).ShouldBe(1);
        results.Count(r => r == AllocationResult.HeldByAnother).ShouldBe(49);
        (await CountAsync("released_at IS NULL")).ShouldBe(1);
    }

    [Fact]
    public async Task Allocate_WhenCallerRollsBack_LeavesNoAllocation()
    {
        var vehicleId = await RentableVehicleAsync();

        var result = await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct), commit: false);

        result.ShouldBe(AllocationResult.Allocated);
        (await CountAsync("TRUE")).ShouldBe(0);
    }

    [Fact]
    public async Task Allocate_WhenTheSameOwnerAsksAgain_AnswersAlreadyHeld()
    {
        var vehicleId = await RentableVehicleAsync();
        var rental = NewRental();
        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, rental, tx, Ct));

        var again = await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, rental, tx, Ct));

        again.ShouldBe(AllocationResult.AlreadyHeld);
        (await CountAsync("TRUE")).ShouldBe(1);
    }

    [Fact]
    public async Task Allocate_WhenVehicleDoesNotExist_AnswersVehicleNotFound()
    {
        var result = await InTransactionAsync((api, tx) => api.AllocateAsync(VehicleId.New(), NewRental(), tx, Ct));

        result.ShouldBe(AllocationResult.VehicleNotFound);
    }

    [Theory]
    [InlineData("service_status = 'maintenance'")]
    [InlineData("battery_pct = 5")]
    [InlineData("is_locked = FALSE")]
    [InlineData("last_location = NULL")]
    public async Task Allocate_WhenVehicleIsNotRentable_AllocatesNothing(string change)
    {
        var vehicleId = await RentableVehicleAsync();
        await ExecuteAsync($"UPDATE fleet.vehicles SET {change}");

        var result = await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct));

        result.ShouldBe(AllocationResult.NotRentable);
        (await CountAsync("TRUE")).ShouldBe(0);
    }

    [Fact]
    public async Task Release_ByTheOwner_LetsTheNextRiderAllocateAndKeepsTheHistory()
    {
        // Arrange
        var vehicleId = await RentableVehicleAsync();
        var first = NewRental();
        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, first, tx, Ct));

        // Act
        await ReleaseAsync(vehicleId, first);
        await ReleaseAsync(vehicleId, first);
        var second = await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct));

        // Assert
        second.ShouldBe(AllocationResult.Allocated);
        (await CountAsync("released_at IS NOT NULL")).ShouldBe(1);
        (await CountAsync("released_at IS NULL")).ShouldBe(1);
    }

    [Fact]
    public async Task StartTripAndRelease_BySomeoneElse_ChangeNothing()
    {
        var vehicleId = await RentableVehicleAsync();
        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct));

        var started = await InTransactionAsync((api, tx) => api.StartTripAsync(vehicleId, NewRental(), tx, Ct));
        await ReleaseAsync(vehicleId, NewRental());

        started.ShouldBeFalse();
        (await CountAsync("released_at IS NULL AND phase = 'reserved'")).ShouldBe(1);
    }

    [Fact]
    public async Task StartTrip_ByTheOwner_MovesTheAllocationToOnTrip()
    {
        var vehicleId = await RentableVehicleAsync();
        var rental = NewRental();

        // Allocate and start in one transaction: a second call must find itself already in it.
        var started = await InTransactionAsync(async (api, tx) =>
        {
            await api.AllocateAsync(vehicleId, rental, tx, Ct);
            return await api.StartTripAsync(vehicleId, rental, tx, Ct);
        });

        started.ShouldBeTrue();
        (await CountAsync("phase = 'on_trip' AND owner_kind = 'rental'")).ShouldBe(1);
    }

    [Fact]
    public async Task Allocation_MovesTheVehicleThroughItsStatesAndRecordsThem()
    {
        // Arrange
        var vehicleId = await RentableVehicleAsync();
        var rental = NewRental();

        // Act: a whole ride, then a request that is given up before the trip
        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, rental, tx, Ct));
        await InTransactionAsync((api, tx) => api.StartTripAsync(vehicleId, rental, tx, Ct));
        await InTransactionAsync((api, tx) => api.StartTripAsync(vehicleId, rental, tx, Ct));
        await ReleaseAsync(vehicleId, rental);
        await ReleaseAsync(vehicleId, rental);
        var second = NewRental();
        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, second, tx, Ct));
        await ReleaseAsync(vehicleId, second);

        // Assert: each step once, naming the rental that caused it
        await using var scope = fixture.Services.CreateAsyncScope();
        var history = await scope.ServiceProvider.GetRequiredService<FleetDbContext>().Set<VehicleStateTransition>()
            .AsNoTracking()
            .Where(t => t.VehicleId == vehicleId && t.CorrelationId != null)
            .OrderBy(t => t.OccurredAt)
            .Select(t => new { t.EventType, t.CorrelationId })
            .ToListAsync(Ct);
        history.Select(t => t.EventType).ShouldBe(
        [
            VehicleEventType.ReservationStart, VehicleEventType.TripStart, VehicleEventType.TripEnd,
            VehicleEventType.ReservationStart, VehicleEventType.ReservationCancel,
        ]);
        history.Select(t => t.CorrelationId).ShouldBe([rental.Id, rental.Id, rental.Id, second.Id, second.Id]);
    }

    [Fact]
    public async Task Allocate_WhenCallerRollsBack_LeavesTheVehicleAvailable()
    {
        var vehicleId = await RentableVehicleAsync();

        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct), commit: false);

        await using var scope = fixture.Services.CreateAsyncScope();
        var vehicle = await scope.ServiceProvider.GetRequiredService<IFleetModuleApi>().GetVehicleAsync(vehicleId, Ct);
        vehicle!.State.ShouldBe("available");
        vehicle.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public async Task Database_WhenASecondOpenAllocationIsInserted_RefusesIt()
    {
        // The invariant does not rest on the code above: the partial unique index enforces it.
        var vehicleId = await RentableVehicleAsync();
        await InTransactionAsync((api, tx) => api.AllocateAsync(vehicleId, NewRental(), tx, Ct));

        var failure = await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(
            """
            INSERT INTO fleet.vehicle_allocations (id, vehicle_id, owner_kind, owner_id, phase, allocated_at)
            SELECT gen_random_uuid(), vehicle_id, owner_kind, gen_random_uuid(), phase, allocated_at FROM fleet.vehicle_allocations
            """));

        failure.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    private static AllocationOwner NewRental() => AllocationOwner.Rental(Guid.CreateVersion7());

    private async Task<VehicleId> RentableVehicleAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.OrderBy(v => v.Code).FirstAsync(Ct);
        vehicle.ReportLocation(new GeoPoint(40.9903, 29.0290), 80, DateTimeOffset.UtcNow, "test").IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        return vehicle.Id;
    }

    private Task<bool> ReleaseAsync(VehicleId vehicleId, AllocationOwner owner) =>
        InTransactionAsync(async (api, tx) =>
        {
            await api.ReleaseAsync(vehicleId, owner, tx, Ct);
            return true;
        });

    private async Task<T> InTransactionAsync<T>(
        Func<IFleetAllocationApi, NpgsqlTransaction, Task<T>> work, bool commit = true)
    {
        // A connection from the application's one data source, as another module's DbContext would hand over.
        await using var connection = await fixture.Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var scope = fixture.Services.CreateAsyncScope();

        var result = await work(scope.ServiceProvider.GetRequiredService<IFleetAllocationApi>(), transaction);

        if (commit)
        {
            await transaction.CommitAsync(Ct);
        }

        return result;
    }

    private async Task<long> CountAsync(string condition)
    {
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM fleet.vehicle_allocations WHERE {condition}", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
