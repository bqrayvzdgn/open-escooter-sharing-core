extern alias simulator;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using simulator::EScooterSharing.Simulator.Devices;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.EndToEndTests;

/// <summary>The MVP, start to finish (05 §4): one rider, one scooter, one paid ride.</summary>
[Trait("Category", "EndToEnd")]
public sealed class RideTests(SystemFixture system) : IClassFixture<SystemFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ride_FromSignUpToPaidReceipt_GoesThroughTheRealSystem()
    {
        // Arrange: a scooter parked on the street and a rider with a card
        await using var scooter = await system.StartScooterAsync(Ct);
        var rider = await SignUpAsync();
        (await rider.PostAsJsonAsync("/payment-methods", new { token = "tok_visa" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        // Find it: it appears once its first report has travelled through MQTT, Telemetry and Fleet.
        var nearby = await NearbyAsync(rider, count: 1);
        var vehicleId = nearby[0].GetProperty("id").GetGuid();
        vehicleId.ShouldBe(scooter.VehicleId);

        // Act: rent. The unlock goes out over MQTT and the scooter's ack starts the ride.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/rentals") { Content = JsonContent.Create(new { vehicleId }) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var accepted = await rider.SendAsync(request, Ct);
        accepted.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var rentalId = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        await RentalAsync(rider, rentalId, r => Status(r) == "active");

        // Ride: the scooter really moves.
        await Eventually.UntilAsync(
            _ => Task.FromResult((scooter.State.Locked, scooter.State.Lat, scooter.State.Lon)),
            s => !s.Locked && Math.Abs(s.Lat - SystemFixture.ParkedLat) + Math.Abs(s.Lon - SystemFixture.ParkedLon) > 0.00005,
            Ct,
            because: "an unlocked scooter rides");

        // End while still rolling: the scooter refuses the lock, stops, and locks when Telemetry asks again.
        var ending = await rider.PostAsync(new Uri($"/rentals/{rentalId}/end", UriKind.Relative), content: null, Ct);
        ending.StatusCode.ShouldBe(HttpStatusCode.Accepted, await ending.Content.ReadAsStringAsync(Ct));
        await Eventually.UntilAsync(
            _ => Task.FromResult(scooter.State.Stopping),
            stopping => stopping,
            Ct,
            because: "a moving scooter refuses the lock and pulls over");
        var completed = await RentalAsync(rider, rentalId, r => Status(r) == "completed");

        // Assert: locked for real, charged once for one started minute, and the scooter is offered again.
        completed.GetProperty("lockConfirmed").GetBoolean().ShouldBeTrue();
        completed.GetProperty("locationVerified").GetBoolean().ShouldBeTrue();
        scooter.State.Locked.ShouldBeTrue();
        scooter.CommandsExecuted.ShouldBe(2);

        var expected = completed.GetProperty("estimatedFeeMinor").GetInt64();
        var payment = await Eventually.UntilAsync(
            ct => GetAsync(rider, $"/payments/{rentalId}", ct),
            p => p.ValueKind == JsonValueKind.Object && Status(p) == "captured",
            Ct,
            because: "the ride should be charged");
        payment.GetProperty("capturedMinor").GetInt64().ShouldBe(expected);
        payment.GetProperty("debtMinor").GetInt64().ShouldBe(0);

        (await NearbyAsync(rider, count: 1))[0].GetProperty("id").GetGuid().ShouldBe(vehicleId);
    }

    private static string? Status(JsonElement body) => body.GetProperty("status").GetString();

    private async Task<HttpClient> SignUpAsync()
    {
        var http = system.CreateApiClient();
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await http.PostAsJsonAsync("/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("accessToken").GetString();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static Task<JsonElement[]> NearbyAsync(HttpClient rider, int count)
    {
        var url = FormattableString.Invariant($"/vehicles/nearby?lat={SystemFixture.ParkedLat}&lon={SystemFixture.ParkedLon}&radiusM=500");
        return Eventually.UntilAsync(
            async ct => (await GetAsync(rider, url, ct)).GetProperty("vehicles").EnumerateArray().ToArray(),
            vehicles => vehicles.Length == count,
            Ct,
            because: "the scooter should be offered to riders");
    }

    private static Task<JsonElement> RentalAsync(HttpClient rider, Guid rentalId, Func<JsonElement, bool> until) =>
        Eventually.UntilAsync(ct => GetAsync(rider, $"/rentals/{rentalId}", ct), until, Ct, because: "the rental should move on");

    private static async Task<JsonElement> GetAsync(HttpClient http, string url, CancellationToken cancellationToken)
    {
        var response = await http.GetAsync(new Uri(url, UriKind.Relative), cancellationToken);
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken) : default;
    }
}
