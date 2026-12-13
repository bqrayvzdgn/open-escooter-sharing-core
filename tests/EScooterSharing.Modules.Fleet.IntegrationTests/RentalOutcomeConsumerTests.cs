using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Seeding;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Fleet.IntegrationTests;

/// <summary>
/// Step 4.3, Fleet side: a reserved vehicle follows its rental's outcome — <see cref="TripStarted"/> to MDS
/// <c>on_trip</c>, <see cref="RentalUnlockFailed"/> back to <c>available</c> (ARCHITECTURE.md §9.2).
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class RentalOutcomeConsumerTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private static readonly GeoPoint Kadikoy = new(40.9903, 29.0290);
    private static readonly DateTimeOffset LocatedAt = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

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
    public async Task Consume_WhenTripStartsTwice_PutsTheVehicleOnTripOnce()
    {
        // Arrange: the same rental's TripStarted under two event ids
        var (vehicleId, rentalId) = await ReservedVehicleAsync();
        var first = Started(vehicleId, rentalId);
        var second = first with { EventId = Guid.CreateVersion7() };

        // Act
        await PublishAsync(first);
        await PublishAsync(second);

        // Assert
        await WaitForInboxThenLoadAsync(first.EventId, vehicleId);
        var vehicle = await WaitForInboxThenLoadAsync(second.EventId, vehicleId);
        vehicle.State.ShouldBe(VehicleState.OnTrip);
        (await QueryAsync(db => db.Set<VehicleStateTransition>().CountAsync(t => t.VehicleId == vehicleId && t.EventType == VehicleEventType.TripStart, Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Consume_WhenUnlockFailsTwice_MakesTheVehicleAvailableOnce()
    {
        // Arrange
        var (vehicleId, rentalId) = await ReservedVehicleAsync();
        var first = UnlockFailed(vehicleId, rentalId);
        var second = first with { EventId = Guid.CreateVersion7() };

        // Act
        await PublishAsync(first);
        await PublishAsync(second);

        // Assert
        await WaitForInboxThenLoadAsync(first.EventId, vehicleId);
        var vehicle = await WaitForInboxThenLoadAsync(second.EventId, vehicleId);
        vehicle.State.ShouldBe(VehicleState.Available);
        var cancels = await QueryAsync(db => db.Set<VehicleStateTransition>().AsNoTracking()
            .Where(t => t.VehicleId == vehicleId && t.EventType == VehicleEventType.ReservationCancel).ToListAsync(Ct));
        cancels.ShouldHaveSingleItem().CorrelationId.ShouldBe(rentalId);
    }

    private async Task<(VehicleId VehicleId, Guid RentalId)> ReservedVehicleAsync()
    {
        var vehicleId = await AvailableVehicleAsync();
        var rentalId = Guid.CreateVersion7();
        var reserved = Reserved(vehicleId, rentalId);
        await PublishAsync(reserved);
        (await WaitForInboxThenLoadAsync(reserved.EventId, vehicleId)).State.ShouldBe(VehicleState.Reserved);
        return (vehicleId, rentalId);
    }

    private static TripStarted Started(VehicleId vehicleId, Guid rentalId) => new()
    {
        RentalId = rentalId,
        VehicleId = vehicleId.Value,
        UserId = Guid.CreateVersion7(),
        StartedAt = LocatedAt.AddMinutes(3),
        StartLocation = Kadikoy,
        OccurredAt = LocatedAt.AddMinutes(3),
    };

    private static RentalUnlockFailed UnlockFailed(VehicleId vehicleId, Guid rentalId) => new()
    {
        RentalId = rentalId,
        VehicleId = vehicleId.Value,
        Reason = RentalUnlockFailureReasons.Timeout,
        OccurredAt = LocatedAt.AddMinutes(3),
    };

    private async Task<VehicleId> AvailableVehicleAsync()
    {
        var vehicleId = await QueryAsync(db => db.Vehicles.AsNoTracking().OrderBy(v => v.Code).Select(v => v.Id).FirstAsync(Ct));
        await ChangeAsync(vehicleId, v => v.ReportLocation(Kadikoy, 80, LocatedAt, "telemetry"));
        return vehicleId;
    }

    private async Task ChangeAsync(VehicleId vehicleId, Func<Vehicle, BuildingBlocks.Domain.Result> change)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.SingleAsync(v => v.Id == vehicleId, Ct);
        change(vehicle).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private static VehicleReserved Reserved(VehicleId vehicleId, Guid rentalId) => new()
    {
        RentalId = rentalId,
        VehicleId = vehicleId.Value,
        ExpiresAt = LocatedAt.AddMinutes(10),
        OccurredAt = LocatedAt.AddMinutes(2),
    };

    private async Task<Vehicle> WaitForInboxThenLoadAsync(Guid eventId, VehicleId vehicleId)
    {
        await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == eventId, Ct)),
            count => count == 1,
            Ct,
            because: "Fleet should consume the rental event");
        return await QueryAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicleId, Ct));
    }

    private Task PublishAsync<T>(T message)
        where T : class => fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }
}
