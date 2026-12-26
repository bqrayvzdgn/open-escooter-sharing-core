using System.Net;
using System.Net.Http.Json;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.Telemetry.Contracts.Vehicles;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary>
/// Ending a ride (04 §6.2, ADR-016): the parking rules on a recent position, the end moment fixed at once, and the ride
/// completing with or without the scooter's lock ack. The test plays the scooter through its events.
/// </summary>
[Collection(RentalsApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class EndRentalTests(RentalsApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "rentals");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task End_WhenParkedInAnAllowedPlace_LocksAndCompletesTheRide()
    {
        // Arrange
        var ride = await StartRideAsync();

        // Act
        var response = await ride.Rider.EndAsync(ride.RentalId, Ct);

        // Assert: accepted with the end fixed, the vehicle still held until the lock or the deadline
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var ending = (await response.Content.ReadFromJsonAsync<RentalDto>(Ct))!;
        ending.Status.ShouldBe("ending");
        ending.LocationVerified.ShouldBe(true);
        ending.LockConfirmed.ShouldBe(false);
        ending.EndedAt.ShouldNotBeNull();
        ending.EstimatedFeeMinor.ShouldBe(ending.QuotedUnlockFeeMinor + ending.QuotedPerMinuteMinor);
        (await fixture.AllocationsOfAsync(ride.RentalId, Ct)).ShouldBe(["on_trip/open"]);

        // ...then the scooter confirms the lock
        await PublishAsync(Ack(ride, await LockCommandIdAsync(ride.RentalId)));
        var completed = await ride.Rider.WaitForStatusAsync(ride.RentalId, "completed", Ct);
        completed.LockConfirmed.ShouldBe(true);
        completed.EndedAt!.Value.ShouldBe(ending.EndedAt.Value, TimeSpan.FromMilliseconds(1));
        (await fixture.AllocationsOfAsync(ride.RentalId, Ct)).ShouldBe(["on_trip/released"]);
        (await fixture.GetVehicleAsync(ride.VehicleId, Ct))!.State.ShouldBe("available");
        (await fixture.OutboxForAsync<TripEnded>(ride.RentalId, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task End_WhenTheScooterStandsWhereRidesMayNotEnd_ReturnsUnprocessableAndTheRideGoesOn()
    {
        // Arrange: ridden onto the pier, where parking is forbidden
        var ride = await StartRideAsync();
        await ReportAsync(ride.VehicleId, RentalsApiFixture.StartForbidden, unlocked: true, seq: 2);

        // Act
        var response = await ride.Rider.EndAsync(ride.RentalId, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.ride_end_not_allowed");
        (await ride.Rider.GetRentalAsync(ride.RentalId, Ct)).Status.ShouldBe("active");
        (await fixture.AllocationsOfAsync(ride.RentalId, Ct)).ShouldBe(["on_trip/open"]);
    }

    [Fact]
    public async Task End_WhenThePositionIsOld_EndsTheRideAndMarksItUnverified()
    {
        // Arrange: the last position is in the forbidden zone, but an hour old, so it proves nothing
        var ride = await StartRideAsync();
        await ReportAsync(ride.VehicleId, RentalsApiFixture.StartForbidden, unlocked: true, seq: 2);
        await using (var connection = new NpgsqlConnection(fixture.PostgresConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("UPDATE fleet.vehicles SET last_seen_at = now() - interval '1 hour' WHERE id = @id", connection);
            command.Parameters.AddWithValue("id", ride.VehicleId);
            await command.ExecuteNonQueryAsync(Ct);
        }

        // Act
        var response = await ride.Rider.EndAsync(ride.RentalId, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await response.Content.ReadFromJsonAsync<RentalDto>(Ct))!.LocationVerified.ShouldBe(false);
    }

    [Fact]
    public async Task End_WhenPressedSeveralTimesAtOnce_EndsTheRideOnce()
    {
        // Arrange
        var ride = await StartRideAsync();

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ride.Rider.EndAsync(ride.RentalId, Ct)));

        // Assert
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Accepted);
        (await LoadAsync(ride.RentalId)).Commands.Count(c => c.Type == DeviceCommandTypes.Lock).ShouldBe(1);
        (await fixture.OutboxForAsync<DeviceCommandRequested>(ride.RentalId, Ct)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task End_WhenTheRideHasNotStarted_ReturnsConflict()
    {
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);
        var accepted = (await (await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct)).Content.ReadFromJsonAsync<RentalDto>(Ct))!;
        await rider.WaitForStatusAsync(accepted.Id, "unlock_pending", Ct);

        var response = await rider.EndAsync(accepted.Id, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.invalid_transition");
    }

    [Fact]
    public async Task End_WhenTheRentalBelongsToSomeoneElse_ReturnsNotFound()
    {
        var ride = await StartRideAsync();
        var other = await fixture.NewRiderAsync(TestCards.Visa, Ct);

        var response = await other.EndAsync(ride.RentalId, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sweep_WhenNoLockAckInTime_CompletesTheRideAndRecordsTheLateAck()
    {
        // Arrange: the scooter went offline as the rider ended the ride (FR-RT-05)
        var ride = await StartRideAsync();
        await ride.Rider.EndAsync(ride.RentalId, Ct);
        var rental = await LoadAsync(ride.RentalId);

        // Act
        var early = await SweepAsync(rental.EndDeadline!.Value - TimeSpan.FromSeconds(1));
        var due = await SweepAsync(rental.EndDeadline.Value + TimeSpan.FromSeconds(1));

        // Assert
        early.ShouldBe(0);
        due.ShouldBe(1);
        var completed = await ride.Rider.GetRentalAsync(ride.RentalId, Ct);
        completed.Status.ShouldBe("completed");
        completed.LockConfirmed.ShouldBe(false);
        (await fixture.AllocationsOfAsync(ride.RentalId, Ct)).ShouldBe(["on_trip/released"]);

        // ...the scooter comes back and locks
        await PublishAsync(Ack(ride, await LockCommandIdAsync(ride.RentalId)));
        await Eventually.UntilAsync(_ => ride.Rider.GetRentalAsync(ride.RentalId, Ct), r => r.LockConfirmed == true, Ct, because: "the late ack should be recorded");
        (await fixture.OutboxForAsync<TripEnded>(ride.RentalId, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AckAndSweep_WhenTheyRaceForTenRides_EachRideEndsOnce()
    {
        // Arrange
        var rides = new List<Ride>();
        for (var i = 0; i < 10; i++)
        {
            var ride = await StartRideAsync();
            await ride.Rider.EndAsync(ride.RentalId, Ct);
            rides.Add(ride);
        }

        var acks = new List<DeviceCommandAcknowledged>();
        foreach (var ride in rides)
        {
            acks.Add(Ack(ride, await LockCommandIdAsync(ride.RentalId)));
        }

        var now = TimeProvider.System.GetUtcNow() + TimeSpan.FromHours(1);

        // Act
        await Task.WhenAll(Task.WhenAll(acks.Select(PublishAsync)), SweepAsync(now), SweepAsync(now), SweepAsync(now));

        // Assert
        foreach (var ride in rides)
        {
            await ride.Rider.WaitForStatusAsync(ride.RentalId, "completed", Ct);
            (await fixture.OutboxForAsync<TripEnded>(ride.RentalId, Ct)).ShouldHaveSingleItem();
            (await fixture.AllocationsOfAsync(ride.RentalId, Ct)).ShouldBe(["on_trip/released"]);
        }
    }

    [Fact]
    public async Task End_AfterwardsTheVehicleIsOfferedOnlyOnceItReportsLocked()
    {
        // Arrange: a completed ride whose scooter never confirmed the lock and still says it is unlocked
        var ride = await StartRideAsync();
        await ride.Rider.EndAsync(ride.RentalId, Ct);
        await SweepAsync(TimeProvider.System.GetUtcNow() + TimeSpan.FromHours(1));
        (await fixture.GetVehicleAsync(ride.VehicleId, Ct))!.IsAvailable.ShouldBeFalse();

        // Act: telemetry says it is locked now
        await ReportAsync(ride.VehicleId, RentalsApiFixture.StartAllowed, unlocked: false, seq: 2);

        // Assert
        (await fixture.GetVehicleAsync(ride.VehicleId, Ct))!.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public async Task End_TheRideIsChargedToTheCard()
    {
        // Arrange
        var ride = await StartRideAsync();

        // Act
        await ride.Rider.EndAsync(ride.RentalId, Ct);
        await PublishAsync(Ack(ride, await LockCommandIdAsync(ride.RentalId)));

        // Assert: the whole way through TripEnded, Billing and the capture job
        await Eventually.UntilAsync(
            _ => ride.Rider.Http.GetStringAsync(new Uri($"/payments/{ride.RentalId}", UriKind.Relative), Ct),
            body => body.Contains("\"status\":\"captured\"", StringComparison.Ordinal),
            Ct,
            because: "the ride should be charged");
    }

    [Fact]
    public async Task Start_WhenAnEarlierRideIsNotPaidFor_ReturnsUnprocessable()
    {
        // Arrange
        var ride = await StartRideAsync(TestCards.CaptureDeclined);
        await ride.Rider.EndAsync(ride.RentalId, Ct);
        await PublishAsync(Ack(ride, await LockCommandIdAsync(ride.RentalId)));
        await Eventually.UntilAsync(
            _ => ride.Rider.Http.GetStringAsync(new Uri($"/payments/{ride.RentalId}", UriKind.Relative), Ct),
            body => body.Contains("\"status\":\"capture_failed\"", StringComparison.Ordinal),
            Ct,
            because: "the capture should be refused");
        var nextVehicle = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);

        // Act
        var response = await ride.Rider.RentAsync(nextVehicle, Guid.NewGuid().ToString(), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.debt_outstanding");
    }

    private async Task<Ride> StartRideAsync(string card = TestCards.Visa)
    {
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(card, Ct);
        var response = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);
        var rentalId = (await response.Content.ReadFromJsonAsync<RentalDto>(Ct))!.Id;
        await rider.WaitForStatusAsync(rentalId, "unlock_pending", Ct);
        var ride = new Ride(rider, rentalId, vehicleId);

        var unlock = (await LoadAsync(rentalId)).Commands.Single(c => c.Type == DeviceCommandTypes.Unlock);
        await PublishAsync(Ack(ride, unlock.CommandId, DeviceCommandTypes.Unlock));
        await rider.WaitForStatusAsync(rentalId, "active", Ct);
        await ReportAsync(vehicleId, RentalsApiFixture.StartAllowed, unlocked: true, seq: 1);
        return ride;
    }

    /// <summary>A device report through Fleet, waited for until Fleet has applied it.</summary>
    private async Task ReportAsync(Guid vehicleId, GeoPoint location, bool unlocked, long seq)
    {
        var at = TimeProvider.System.GetUtcNow();
        await PublishAsync(new VehiclePositionChanged
        {
            VehicleId = vehicleId,
            Location = location,
            AccuracyM = 5,
            SpeedKph = 0,
            BatteryPct = 80,
            DeviceTs = at,
            IsOnTrip = unlocked,
            Epoch = 1,
            Seq = seq,
            OccurredAt = at,
        });
        await Eventually.UntilAsync(
            _ => fixture.GetVehicleAsync(vehicleId, Ct),
            v => v is not null && v.LastLocation == location && v.IsLocked == !unlocked,
            Ct,
            because: "Fleet should apply the report");
    }

    private static DeviceCommandAcknowledged Ack(Ride ride, Guid commandId, string type = DeviceCommandTypes.Lock) => new()
    {
        CommandId = commandId,
        VehicleId = ride.VehicleId,
        Type = type,
        Result = DeviceCommandResults.Ok,
        DeviceTs = TimeProvider.System.GetUtcNow(),
        AfterExpiry = false,
        CorrelationId = ride.RentalId,
        OccurredAt = TimeProvider.System.GetUtcNow(),
    };

    private async Task<Guid> LockCommandIdAsync(Guid rentalId) =>
        (await LoadAsync(rentalId)).Commands.Single(c => c.Type == DeviceCommandTypes.Lock).CommandId;

    private Task<Rental> LoadAsync(Guid rentalId) => fixture.QueryRentalsAsync(async db =>
        await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(db.Rentals, r => r.Id == new RentalId(rentalId), Ct));

    private async Task<int> SweepAsync(DateTimeOffset now)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EndTimeoutSweeper>().SweepOnceAsync(now, Ct);
    }

    private Task PublishAsync<T>(T message)
        where T : class => fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private sealed record Ride(Rider Rider, Guid RentalId, Guid VehicleId);
}
