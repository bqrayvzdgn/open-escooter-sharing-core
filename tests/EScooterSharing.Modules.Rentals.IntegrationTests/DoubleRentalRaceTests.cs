using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary>
/// ARCHITECTURE.md §9.1 (K6): many riders press "Rent" on the same scooter at the same moment. Every request passes
/// the "is it free?" checks; only the partial unique index can pick one winner. Never delete, skip or weaken these.
/// </summary>
[Collection(RentalsApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class DoubleRentalRaceTests(RentalsApiFixture fixture) : IAsyncLifetime
{
    private const int Riders = 50;

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "rentals");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Post_WhenFiftyRidersRentTheSameVehicleAtOnce_ExactlyOneWins()
    {
        // Arrange
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var riders = await Task.WhenAll(Enumerable.Range(0, Riders).Select(_ => fixture.NewRiderAsync(TestCards.Visa, Ct)));
        using var start = new SemaphoreSlim(0);

        // Act: every request waits at the same line, then all go together
        var requests = riders.Select(async rider =>
        {
            await start.WaitAsync(Ct);
            return await rider.RentAsync(vehicleId, Guid.NewGuid().ToString(), Ct);
        }).ToList();
        start.Release(Riders);
        var responses = await Task.WhenAll(requests);

        // Assert: one 202, every other one a 409
        responses.Count(r => r.StatusCode == HttpStatusCode.Accepted).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(Riders - 1);

        // Every loser was refused by Fleet's allocation, whose answer is that someone else has the vehicle.
        foreach (var lost in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            (await lost.ProblemTypeAsync(Ct)).ShouldBe("rentals.vehicle_already_rented");
        }

        // The losers' transactions left nothing behind.
        (await fixture.QueryRentalsAsync(db => db.IdempotencyKeys.CountAsync(Ct))).ShouldBe(1);
        var rentals = await fixture.QueryRentalsAsync(db => db.Rentals.AsNoTracking().Where(r => r.VehicleId == new VehicleId(vehicleId)).ToListAsync(Ct));
        rentals.ShouldHaveSingleItem();
        (await fixture.AllocationsOfAsync(rentals[0].Id.Value, Ct)).ShouldBe(["reserved/open"]);
        var winner = responses.Single(r => r.StatusCode == HttpStatusCode.Accepted);
        (await winner.Content.ReadFromJsonAsync<RentalDto>(Ct))!.Id.ShouldBe(rentals[0].Id.Value);
    }

    [Fact]
    public async Task Post_WhenTheSameRequestIsSentTenTimesAtOnce_CreatesOneRentalAndAnswersAllTheSame()
    {
        // Arrange: a double (or tenfold) tap; the app sends the same Idempotency-Key every time
        var vehicleId = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);
        var key = Guid.NewGuid().ToString();
        using var start = new SemaphoreSlim(0);

        // Act
        var requests = Enumerable.Range(0, 10).Select(async _ =>
        {
            await start.WaitAsync(Ct);
            return await rider.RentAsync(vehicleId, key, Ct);
        }).ToList();
        start.Release(10);
        var responses = await Task.WhenAll(requests);

        // Assert
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Accepted);
        var ids = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<RentalDto>(Ct))!.Id));
        ids.Distinct().ShouldHaveSingleItem();
        (await fixture.QueryRentalsAsync(db => db.Rentals.CountAsync(r => r.VehicleId == new VehicleId(vehicleId), Ct))).ShouldBe(1);
        (await fixture.QueryRentalsAsync(db => db.IdempotencyKeys.CountAsync(k => k.Key == key, Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Post_WhenRiderAlreadyHasAnOpenRental_RefusesASecondVehicle()
    {
        // Arrange
        var first = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var second = await fixture.TakeVehicleAsync(RentalsApiFixture.StartAllowed, Ct);
        var rider = await fixture.NewRiderAsync(TestCards.Visa, Ct);
        (await rider.RentAsync(first, Guid.NewGuid().ToString(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        // Act
        var response = await rider.RentAsync(second, Guid.NewGuid().ToString(), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ProblemTypeAsync(Ct)).ShouldBe("rentals.user_has_open_rental");
        (await fixture.QueryRentalsAsync(db => db.Rentals.CountAsync(r => r.Status != RentalStatus.Cancelled && r.VehicleId == new VehicleId(second), Ct))).ShouldBe(0);
    }
}
