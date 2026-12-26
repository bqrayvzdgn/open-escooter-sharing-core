using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary><c>POST /rentals</c> and <c>GET /rentals/{id}</c> through HTTP, the bus and every module involved.</summary>
[Collection(RentalsApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class StartRentalTests(RentalsApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "rentals");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Post_WhenEverythingIsFine_HoldsThePaymentSendsTheUnlockAndReservesTheVehicle()
    {
        // Arrange
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);

        // Act
        var response = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);

        // Assert: accepted at once, with the price of the default plan
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var accepted = (await response.Content.ReadFromJsonAsync<RentalDto>(Ct))!;
        response.Headers.Location!.ToString().ShouldBe($"/rentals/{accepted.Id}");
        accepted.Status.ShouldBe("payment_pending");
        accepted.Mode.ShouldBe("instant");
        accepted.QuotedUnlockFeeMinor.ShouldBe(1000);
        accepted.Currency.ShouldBe("TRY");

        // ...then Billing holds the money and the rental waits for the scooter
        var pending = await rider.WaitForStatusAsync(accepted.Id, "unlock_pending", Ct);
        pending.UnlockDeadline.ShouldNotBeNull();

        (await fixture.OutboxForAsync<RentalRequested>(accepted.Id, Ct)).ShouldHaveSingleItem();
        var unlock = await fixture.OutboxForAsync<DeviceCommandRequested>(accepted.Id, Ct);
        unlock.Count.ShouldBe(1);
        using (var command = JsonDocument.Parse(unlock[0].Payload))
        {
            command.RootElement.GetProperty("type").GetString().ShouldBe(DeviceCommandTypes.Unlock);
            command.RootElement.GetProperty("correlationId").GetGuid().ShouldBe(accepted.Id);
            command.RootElement.GetProperty("vehicleId").GetGuid().ShouldBe(vehicleId);
        }

        // The vehicle was allocated in the same transaction as the rental: nothing to wait for.
        (await fixture.AllocationsOfAsync(accepted.Id, Ct)).ShouldBe(["reserved/open"]);
        (await fixture.GetVehicleAsync(vehicleId, Ct))!.State.ShouldBe("reserved");
    }

    [Fact]
    public async Task Post_WhenVehicleStandsWhereRidesMayNotStart_ReturnsUnprocessableAndStoresNothing()
    {
        // Arrange: K15 — the vehicle is parked on the Rıhtım, where the zone forbids starting
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartForbidden, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);

        // Act
        var response = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.ride_start_not_allowed");
        (await fixture.QueryRentalsAsync(db => db.Rentals.CountAsync(r => r.VehicleId == new VehicleId(vehicleId), Ct))).ShouldBe(0);
        (await fixture.QueryRentalsAsync(db => db.IdempotencyKeys.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Post_WhenTheCardIsDeclined_CancelsTheRentalAndLeavesTheVehicleAvailable()
    {
        // Arrange
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Decline, Ct);

        // Act
        var response = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var id = (await response.Content.ReadFromJsonAsync<RentalDto>(Ct))!.Id;
        var cancelled = await rider.WaitForStatusAsync(id, "cancelled", Ct);
        cancelled.FailureReason.ShouldBe(PaymentFailureReasons.Declined);
        (await fixture.OutboxForAsync<DeviceCommandRequested>(id, Ct)).ShouldBeEmpty();
        (await fixture.GetVehicleAsync(vehicleId, Ct))!.State.ShouldBe("available");
        (await fixture.AllocationsOfAsync(id, Ct)).ShouldBe(["reserved/released"]);
    }

    [Fact]
    public async Task Post_AfterTheCardWasDeclined_TheRiderMayRentAgain()
    {
        // Arrange: a cancelled rental is no longer "open", so it blocks neither the rider nor the vehicle
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Decline, Ct);
        var first = (await (await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct)).Content.ReadFromJsonAsync<RentalDto>(Ct))!;
        await rider.WaitForStatusAsync(first.Id, "cancelled", Ct);

        // Act
        var again = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);

        // Assert
        again.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Post_WhenTheKeyIsReusedForAnotherVehicle_ReturnsUnprocessable()
    {
        // Arrange
        var first = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var other = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);
        var key = Guid.NewGuid().ToString();
        (await rider.RentAsync(first, key, Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        // Act
        var response = await rider.RentAsync(other, key, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.idempotency_key_reused");
    }

    [Fact]
    public async Task Post_WithoutIdempotencyKey_ReturnsBadRequest()
    {
        // Arrange
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);

        // Act
        var response = await rider.RentAsync(vehicleId, idempotencyKey: null, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.idempotency_key_required");
    }

    [Fact]
    public async Task Post_WhenRiderHasNoCard_ReturnsUnprocessable()
    {
        // Arrange
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(cardToken: null, Ct);

        // Act
        var response = await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.payment_method_required");
    }

    [Fact]
    public async Task Post_WhenVehicleDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);

        // Act
        var response = await rider.RentAsync(Guid.CreateVersion7(), Guid.NewGuid().ToString(), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.vehicle_not_found");
    }

    [Fact]
    public async Task Post_WithoutToken_ReturnsUnauthorized()
    {
        // Act
        var response = await fixture.CreateClient().PostAsJsonAsync("/rentals", new { vehicleId = Guid.CreateVersion7() }, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WhenTheRentalBelongsToSomeoneElse_ReturnsNotFound()
    {
        // Arrange
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var owner = await fixture.NewRiderAsync(TestCards.Visa, Ct);
        var id = (await (await owner.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct)).Content.ReadFromJsonAsync<RentalDto>(Ct))!.Id;
        var stranger = await fixture.NewRiderAsync(cardToken: null, Ct);

        // Act
        var response = await stranger.Http.GetAsync($"/rentals/{id}", Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
