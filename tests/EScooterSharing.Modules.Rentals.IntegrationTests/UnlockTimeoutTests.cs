using System.Net.Http.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary>
/// ARCHITECTURE.md §9.2, a "hard problem" test (§15: never deleted, skipped or weakened): the unlock command gets no
/// answer, a late answer, or an answer at the very moment the deadline passes. Every rental must end with exactly one
/// outcome: a trip, or a failed unlock with the vehicle and the payment given back.
/// </summary>
/// <remarks>
/// The scooter's answers are published on the bus the way Telemetry publishes them. The sweeper is called with an
/// explicit "now" (deadline + 1 s) instead of waiting for the clock; the fixture's unlock timeout is long enough that
/// the hosted sweeper never interferes.
/// </remarks>
[Collection(RentalsApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class UnlockTimeoutTests(RentalsApiFixture fixture) : IAsyncLifetime
{
    private const int RacingRentals = 20;

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "rentals");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Sweep_WhenNoAckBeforeDeadline_FailsTheRentalFreesTheVehicleAndReleasesThePayment()
    {
        // Arrange
        var pending = await StartPendingRentalAsync();

        // Act
        var swept = await SweepAsync(pending.Deadline + TimeSpan.FromSeconds(1));

        // Assert
        swept.ShouldBe(1);
        var rental = await pending.Rider.WaitForStatusAsync(pending.RentalId, "unlock_failed", Ct);
        rental.FailureReason.ShouldBe(RentalUnlockFailureReasons.Timeout);
        await WaitForVehicleStateAsync(pending.VehicleId, "available");
        (await fixture.AllocationsOfAsync(pending.RentalId, Ct)).ShouldBe(["reserved/released"]);
        await Eventually.UntilAsync(_ => PaymentStatusAsync(pending.RentalId), s => s == "released", Ct, because: "Billing should release the hold");
        (await fixture.OutboxForAsync<RentalUnlockFailed>(pending.RentalId, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Sweep_WhenTheDeadlineHasNotPassed_LeavesTheRentalPending()
    {
        // Arrange
        var pending = await StartPendingRentalAsync();

        // Act
        var swept = await SweepAsync(pending.Deadline - TimeSpan.FromSeconds(1));

        // Assert
        swept.ShouldBe(0);
        (await pending.Rider.GetRentalAsync(pending.RentalId, Ct)).Status.ShouldBe("unlock_pending");
    }

    [Fact]
    public async Task Ack_WhenOkBeforeDeadline_StartsTheTrip()
    {
        // Arrange
        var pending = await StartPendingRentalAsync();

        // Act
        await PublishAsync(Ack(pending, DeviceCommandResults.Ok));

        // Assert
        var rental = await pending.Rider.WaitForStatusAsync(pending.RentalId, "active", Ct);
        rental.StartedAt.ShouldNotBeNull();
        await WaitForVehicleStateAsync(pending.VehicleId, "on_trip");
        (await fixture.AllocationsOfAsync(pending.RentalId, Ct)).ShouldBe(["on_trip/open"]);
        var tripStarted = (await fixture.OutboxForAsync<TripStarted>(pending.RentalId, Ct)).ShouldHaveSingleItem();
        tripStarted.Payload.ShouldContain(RentalsApiFixture.StartAllowed.Lat.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Ack_WhenTheSameAckArrivesTwice_StartsOneTrip()
    {
        // Arrange: a lost broker ack makes RabbitMQ deliver the same message again
        var pending = await StartPendingRentalAsync();
        var ack = Ack(pending, DeviceCommandResults.Ok);
        var counter = fixture.Services.GetRequiredService<ConsumedCounter>();
        var before = counter.Of<DeviceCommandAcknowledged>();

        // Act
        await PublishAsync(ack);
        await PublishAsync(ack);

        // Assert
        await pending.Rider.WaitForStatusAsync(pending.RentalId, "active", Ct);
        await Eventually.UntilAsync(_ => Task.FromResult(counter.Of<DeviceCommandAcknowledged>() - before), n => n >= 2, Ct, because: "both copies should be consumed");
        (await fixture.QueryRentalsAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == ack.EventId, Ct))).ShouldBe(1);
        (await fixture.OutboxForAsync<TripStarted>(pending.RentalId, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Ack_WhenRejected_FailsTheRental()
    {
        // Arrange
        var pending = await StartPendingRentalAsync();

        // Act
        await PublishAsync(Ack(pending, DeviceCommandResults.Rejected));

        // Assert
        var rental = await pending.Rider.WaitForStatusAsync(pending.RentalId, "unlock_failed", Ct);
        rental.FailureReason.ShouldBe(RentalUnlockFailureReasons.Rejected);
        await WaitForVehicleStateAsync(pending.VehicleId, "available");
        (await fixture.AllocationsOfAsync(pending.RentalId, Ct)).ShouldBe(["reserved/released"]);
        (await fixture.OutboxForAsync<TripStarted>(pending.RentalId, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Expired_WhenStillPending_FailsTheRental()
    {
        // Arrange
        var pending = await StartPendingRentalAsync();

        // Act
        await PublishAsync(new DeviceCommandExpired
        {
            CommandId = pending.UnlockCommandId,
            VehicleId = pending.VehicleId,
            Type = DeviceCommandTypes.Unlock,
            Attempts = 3,
            CorrelationId = pending.RentalId,
            OccurredAt = TimeProvider.System.GetUtcNow(),
        });

        // Assert
        var rental = await pending.Rider.WaitForStatusAsync(pending.RentalId, "unlock_failed", Ct);
        rental.FailureReason.ShouldBe(RentalUnlockFailureReasons.Timeout);
        (await SweepAsync(pending.Deadline + TimeSpan.FromSeconds(1))).ShouldBe(0);
        (await fixture.OutboxForAsync<RentalUnlockFailed>(pending.RentalId, Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Ack_WhenItArrivesAfterTheRentalFailed_SendsOneCompensatingLock()
    {
        // Arrange: the sweeper gave up; then the scooter's ok shows up, twice under different event ids
        var pending = await StartPendingRentalAsync();
        await SweepAsync(pending.Deadline + TimeSpan.FromSeconds(1));
        await pending.Rider.WaitForStatusAsync(pending.RentalId, "unlock_failed", Ct);
        var first = Ack(pending, DeviceCommandResults.Ok, afterExpiry: true);
        var second = Ack(pending, DeviceCommandResults.Ok, afterExpiry: true);

        // Act
        await PublishAsync(first);
        await PublishAsync(second);

        // Assert
        await WaitForInboxAsync(first.EventId, second.EventId);
        var rental = await LoadAsync(pending.RentalId);
        rental.Status.ShouldBe(RentalStatus.UnlockFailed);
        rental.Commands.Count(c => c.Type == DeviceCommandTypes.Lock).ShouldBe(1);
        rental.Events.Count(e => e.Type == RentalEventTypes.LateUnlockCompensated).ShouldBe(1);
        (await fixture.OutboxForAsync<DeviceCommandRequested>(pending.RentalId, Ct)).Count.ShouldBe(2); // unlock + lock
        (await fixture.OutboxForAsync<TripStarted>(pending.RentalId, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task AckAndSweep_WhenTheyRaceForTwentyRentals_EachRentalHasExactlyOneOutcome()
    {
        // Arrange: twenty rentals whose deadline has passed and whose ok ack arrives at the same moment
        var rentals = new List<PendingRental>();
        for (var i = 0; i < RacingRentals; i++)
        {
            rentals.Add(await StartPendingRentalAsync());
        }

        var acks = rentals.Select(r => Ack(r, DeviceCommandResults.Ok)).ToList();
        var now = rentals.Max(r => r.Deadline) + TimeSpan.FromSeconds(1);

        // Act: the acks and three sweepers (think three API replicas) at once
        await Task.WhenAll(
            Task.WhenAll(acks.Select(PublishAsync)),
            SweepAsync(now),
            SweepAsync(now),
            SweepAsync(now));

        // Assert
        await WaitForInboxAsync([.. acks.Select(a => a.EventId)]);
        var outcomes = new List<RentalStatus>();
        foreach (var pending in rentals)
        {
            var rental = await LoadAsync(pending.RentalId);
            var started = (await fixture.OutboxForAsync<TripStarted>(pending.RentalId, Ct)).Count;
            var failed = (await fixture.OutboxForAsync<RentalUnlockFailed>(pending.RentalId, Ct)).Count;
            var locks = rental.Commands.Count(c => c.Type == DeviceCommandTypes.Lock);
            outcomes.Add(rental.Status);

            if (rental.Status == RentalStatus.Active)
            {
                (started, failed, locks).ShouldBe((1, 0, 0), $"rental {pending.RentalId} started");
            }
            else
            {
                rental.Status.ShouldBe(RentalStatus.UnlockFailed);
                (started, failed, locks).ShouldBe((0, 1, 1), $"rental {pending.RentalId} failed and was compensated");
            }
        }

        TestContext.Current.SendDiagnosticMessage(
            $"Race outcome: {outcomes.Count(s => s == RentalStatus.Active)} active, {outcomes.Count(s => s == RentalStatus.UnlockFailed)} unlock_failed");
    }

    private async Task<PendingRental> StartPendingRentalAsync()
    {
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);
        var response = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);
        response.IsSuccessStatusCode.ShouldBeTrue();
        var rentalId = (await response.Content.ReadFromJsonAsync<RentalDto>(Ct))!.Id;

        var rental = await rider.WaitForStatusAsync(rentalId, "unlock_pending", Ct);

        // The answers below must find the vehicle reserved, as they would in production (the ack needs an MQTT round trip).
        await WaitForVehicleStateAsync(vehicleId, "reserved");
        var unlock = (await LoadAsync(rentalId)).Commands.Single(c => c.Type == DeviceCommandTypes.Unlock);
        return new PendingRental(rider, rentalId, vehicleId, unlock.CommandId, rental.UnlockDeadline!.Value);
    }

    private async Task<int> SweepAsync(DateTimeOffset now)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UnlockTimeoutSweeper>().SweepOnceAsync(now, Ct);
    }

    private Task<Rental> LoadAsync(Guid rentalId) =>
        fixture.QueryRentalsAsync(db => db.Rentals.AsNoTracking().SingleAsync(r => r.Id == new RentalId(rentalId), Ct));

    private Task<Fleet.Contracts.VehicleSnapshot?> WaitForVehicleStateAsync(Guid vehicleId, string state) =>
        Eventually.UntilAsync(_ => fixture.GetVehicleAsync(vehicleId, Ct), v => v?.State == state, Ct, because: $"Fleet should move the vehicle to {state}");

    private Task<int> WaitForInboxAsync(params Guid[] eventIds) =>
        Eventually.UntilAsync(
            _ => fixture.QueryRentalsAsync(db => db.Set<InboxMessage>().CountAsync(m => eventIds.Contains(m.MessageId), Ct)),
            n => n == eventIds.Length,
            Ct,
            because: "every ack should be processed");

    private async Task<string?> PaymentStatusAsync(Guid rentalId)
    {
        // Reads Billing's table only to observe the outcome; production code never crosses schemas.
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT status FROM billing.payments WHERE rental_id = @id", connection);
        command.Parameters.AddWithValue("id", rentalId);
        return (string?)await command.ExecuteScalarAsync(Ct);
    }

    private Task PublishAsync<T>(T message)
        where T : class => fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private static DeviceCommandAcknowledged Ack(PendingRental pending, string result, bool afterExpiry = false) => new()
    {
        CommandId = pending.UnlockCommandId,
        VehicleId = pending.VehicleId,
        Type = DeviceCommandTypes.Unlock,
        Result = result,
        Reason = result == DeviceCommandResults.Rejected ? "locked_by_operator" : null,
        DeviceTs = TimeProvider.System.GetUtcNow(),
        AfterExpiry = afterExpiry,
        CorrelationId = pending.RentalId,
        OccurredAt = TimeProvider.System.GetUtcNow(),
    };

    private sealed record PendingRental(Rider Rider, Guid RentalId, Guid VehicleId, Guid UnlockCommandId, DateTimeOffset Deadline);
}
