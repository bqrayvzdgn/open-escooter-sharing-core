using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.EndToEndTests;

/// <summary>The development tool that shows a ride sees what really travels through RabbitMQ and MQTT.</summary>
[Trait("Category", "EndToEnd")]
public sealed class FlowViewerTests(SystemFixture system) : IClassFixture<SystemFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Feed_WhenARideIsStartedThroughTheViewer_ShowsTheEventsAndDeviceMessages()
    {
        // Arrange: the viewer listens before anything happens
        using var viewer = system.CreateFlowViewerClient();
        await using var scooter = await system.StartScooterAsync(Ct);
        using var feed = await viewer.GetStreamAsync(new Uri("/feed", UriKind.Relative), Ct);
        using var reader = new StreamReader(feed);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // The first position report proves that the MQTT side is subscribed.
        await ReadUntilAsync(reader, seen, "device telemetry");

        // Act: sign up and rent, through the viewer's forwarder
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await viewer.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await viewer.PostAsJsonAsync("/api/auth/login", new { email, password }, Ct);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("accessToken").GetString();
        viewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await viewer.PostAsJsonAsync("/api/payment-methods", new { token = "tok_visa" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        // The API learns the scooter's position through Telemetry; only then may it be rented.
        await Eventually.UntilAsync(
            async ct =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/rentals")
                {
                    Content = JsonContent.Create(new { vehicleId = scooter.VehicleId }),
                };
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                return (await viewer.SendAsync(request, ct)).StatusCode;
            },
            status => status == HttpStatusCode.Accepted,
            Ct,
            because: "the parked scooter should become rentable");

        // Assert
        await ReadUntilAsync(
            reader, seen, "event RentalRequested", "event DeviceCommandRequested", "device commands", "device commands/ack", "event TripStarted");
        var zones = await viewer.GetFromJsonAsync<JsonElement>("/zones.json", Ct);
        zones.GetProperty("data").TryGetProperty("geofencing_zones", out _).ShouldBeTrue();
    }

    private static async Task ReadUntilAsync(StreamReader reader, HashSet<string> seen, params string[] wanted)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        while (!wanted.All(seen.Contains))
        {
            var line = await reader.ReadLineAsync(timeout.Token);
            line.ShouldNotBeNull("the feed should stay open");
            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                var entry = JsonDocument.Parse(line["data: ".Length..]).RootElement;
                seen.Add($"{entry.GetProperty("source").GetString()} {entry.GetProperty("name").GetString()}");
            }
        }
    }
}
