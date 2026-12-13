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
/// Step 4.2, Fleet side: a rental's <see cref="VehicleReserved"/> moves an available vehicle to MDS <c>reserved</c>;
/// a vehicle that went into maintenance meanwhile stays as it is (ARCHITECTURE.md §9.1, last point).
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class VehicleReservedConsumerTests(FleetApiFixture fixture) : IAsyncLifetime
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
    public async Task Consume_WhenVehicleIsAvailable_ReservesItForTheRental()
    {
        // Arrange
        var vehicleId = await AvailableVehicleAsync();
        var reserved = Reserved(vehicleId);

        // Act
        await PublishAsync(reserved);

        // Assert: reserved, and the history names the rental as the cause
        var vehicle = await WaitForInboxThenLoadAsync(reserved.EventId, vehicleId);
        vehicle.State.ShouldBe(VehicleState.Reserved);
        var last = await QueryAsync(db => db.Set<VehicleStateTransition>().AsNoTracking()
            .Where(t => t.VehicleId == vehicleId).OrderByDescending(t => t.Id).FirstAsync(Ct));
        last.EventType.ShouldBe(VehicleEventType.ReservationStart);
        last.CorrelationId.ShouldBe(reserved.RentalId);
    }

    [Fact]
    public async Task Consume_WhenTheSameRentalIsReservedTwice_StaysReserved()
    {
        // Arrange: the same rental under two event ids; the second transition (reserved → reserved) is refused
        var vehicleId = await AvailableVehicleAsync();
        var first = Reserved(vehicleId);
        var second = first with { EventId = Guid.CreateVersion7() };

        // Act
        await PublishAsync(first);
        await PublishAsync(second);

        // Assert
        await WaitForInboxThenLoadAsync(first.EventId, vehicleId);
        var vehicle = await WaitForInboxThenLoadAsync(second.EventId, vehicleId);
        vehicle.State.ShouldBe(VehicleState.Reserved);
        (await QueryAsync(db => db.Set<VehicleStateTransition>().CountAsync(t => t.VehicleId == vehicleId && t.EventType == VehicleEventType.ReservationStart, Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Consume_WhenVehicleWentIntoMaintenance_LeavesItAlone()
    {
        // Arrange: the narrow window of §9.1 — maintenance a moment after the rental was stored
        var vehicleId = await AvailableVehicleAsync();
        await ChangeAsync(vehicleId, v => v.Apply(VehicleEventType.Maintenance, LocatedAt.AddMinutes(1), "operator"));
        var reserved = Reserved(vehicleId);

        // Act
        await PublishAsync(reserved);

        // Assert
        var vehicle = await WaitForInboxThenLoadAsync(reserved.EventId, vehicleId);
        vehicle.State.ShouldBe(VehicleState.NonOperational);
    }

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

    private static VehicleReserved Reserved(VehicleId vehicleId) => new()
    {
        RentalId = Guid.CreateVersion7(),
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
            because: "Fleet should consume VehicleReserved");
        return await QueryAsync(db => db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicleId, Ct));
    }

    private Task PublishAsync(VehicleReserved message) => fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }
}
