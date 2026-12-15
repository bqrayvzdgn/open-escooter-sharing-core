using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Infrastructure.Geo;
using EScooterSharing.Modules.Fleet.Seeding;
using EScooterSharing.TestInfrastructure;
using Npgsql;

namespace EScooterSharing.Modules.Fleet.IntegrationTests;

public sealed record NearbyVehicleDto(Guid Id, string Code, Guid VehicleTypeId, double Lat, double Lon, int DistanceM, int? BatteryPct);

public sealed record NearbyVehiclesDto(IReadOnlyList<NearbyVehicleDto> Vehicles);

/// <summary>
/// A2 "done" criterion (ADR-008): <c>GET /vehicles/nearby</c> is answered by PostGIS alone. There is no second copy
/// of the map, so a state change is visible on the very next request and the test needs no polling. The partial
/// GiST index is what keeps the query fast, so one test checks that the planner can use it.
/// </summary>
[Collection(FleetApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class NearbyVehiclesTests(FleetApiFixture fixture) : IAsyncLifetime
{
    private const string Source = "integration-test";
    private const double MetresPerDegreeLat = 111_320;

    // Kadıköy; the test vehicles are placed at known distances from here.
    private static readonly GeoPoint Center = new(40.9903, 29.0290);

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "fleet");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _reset.ResetAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GetNearby_WhenVehiclesAround_ReturnsOnlyAvailableInRadiusSortedByDistance()
    {
        // Arrange: 0001 at 300 m, 0002 at 100 m, 0003 at 2 km (outside), 0004 at 50 m but taken off the street,
        // 0005 never reported a position (still unknown).
        await SeedAsync();
        await PlaceAsync("KDK-0001", North(Center, 300));
        await PlaceAsync("KDK-0002", East(Center, 100));
        await PlaceAsync("KDK-0003", North(Center, 2_000));
        await PlaceAsync("KDK-0004", North(Center, 50));
        await ApplyAsync("KDK-0004", VehicleEventType.RebalancePickUp);
        var http = await CreateSignedInClientAsync();

        // Act
        var result = await GetNearbyAsync(http, Center, radiusM: 500);

        // Assert
        result.Vehicles.Select(v => v.Code).ShouldBe(["KDK-0002", "KDK-0001"]);
        result.Vehicles[0].DistanceM.ShouldBeInRange(95, 105);
        result.Vehicles[1].DistanceM.ShouldBeInRange(295, 305);
        result.Vehicles[0].BatteryPct.ShouldBe(80);
    }

    [Fact]
    public async Task GetNearby_WhenVehicleLeavesAvailable_IsNotListedAnymore()
    {
        // Arrange
        await SeedAsync();
        await PlaceAsync("KDK-0001", North(Center, 100));
        var http = await CreateSignedInClientAsync();
        (await GetNearbyAsync(http, Center, 500)).Vehicles.ShouldHaveSingleItem();

        // Act: a rider reserves it.
        await ApplyAsync("KDK-0001", VehicleEventType.ReservationStart);

        // Assert: PostgreSQL is the only source, so the very next request already shows it.
        (await GetNearbyAsync(http, Center, 500)).Vehicles.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetNearby_WhenQueried_CanUseTheGistIndex()
    {
        // Arrange
        await SeedAsync();
        await PlaceAsync("KDK-0001", North(Center, 100));

        // Act: with a handful of rows a sequential scan is cheaper, so forbid it to see whether the partial GiST index
        // ix_vehicles_available_location can serve the same filter the endpoint uses (ST_DWithin on geography).
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var off = new NpgsqlCommand("SET LOCAL enable_seqscan = off", connection, transaction))
        {
            await off.ExecuteNonQueryAsync(Ct);
        }

        await using var explain = new NpgsqlCommand(
            """
            EXPLAIN SELECT id FROM fleet.vehicles
            WHERE vehicle_state = 'available' AND last_location IS NOT NULL
              AND ST_DWithin(last_location::geography, ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography, 500)
            """,
            connection,
            transaction);
        explain.Parameters.AddWithValue("lon", Center.Lon);
        explain.Parameters.AddWithValue("lat", Center.Lat);
        var plan = new StringBuilder();
        await using (var reader = await explain.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                plan.AppendLine(reader.GetString(0));
            }
        }

        // Assert
        plan.ToString().ShouldContain("ix_vehicles_available_location");
    }

    [Fact]
    public async Task GetNearby_WhenRadiusIsAboveTheMaximum_Returns400()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();
        var max = fixture.Services.GetRequiredService<IOptions<FleetGeoOptions>>().Value.MaxRadiusM;

        // Act
        var response = await http.GetAsync(NearbyUrl(Center, max + 1), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(FleetErrors.InvalidSearchRadius.Code);
    }

    [Fact]
    public async Task GetNearby_WhenLatitudeIsOutOfRange_Returns400()
    {
        // Arrange
        var http = await CreateSignedInClientAsync();

        // Act
        var response = await http.GetAsync("/vehicles/nearby?lat=91&lon=29", Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(FleetErrors.InvalidCoordinates.Code);
    }

    [Fact]
    public async Task GetNearby_WithoutToken_Returns401()
    {
        // Act
        var response = await fixture.CreateClient().GetAsync(NearbyUrl(Center, 500), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Seed_WhenPlacingVehicles_MakesEveryVehicleAvailableInsideTheArea()
    {
        // Arrange
        const int spreadM = 1_000;
        var options = Options.Create(new FleetSeedOptions
        {
            Enabled = true,
            VehicleCount = FleetApiFixture.SeedVehicleCount,
            VehicleCodePrefix = "KDK",
            MaxRangeM = 30_000,
            PlaceVehicles = true,
            CenterLat = Center.Lat,
            CenterLon = Center.Lon,
            SpreadM = spreadM,
        });

        // Act: twice, like two restarts; the second run must change nothing.
        await SeedWithAsync(options);
        await SeedWithAsync(options);

        // Assert
        var vehicles = await QueryAsync(db => db.Vehicles.AsNoTracking().ToListAsync(Ct));
        vehicles.Count.ShouldBe(FleetApiFixture.SeedVehicleCount);
        vehicles.ShouldAllBe(v => v.State == VehicleState.Available && v.LastLocation != null && v.BatteryPct != null);
        vehicles.ShouldAllBe(v => DistanceM(Center, v.LastLocation!.Value) <= spreadM);
        var transitions = await QueryAsync(db => db.Set<VehicleStateTransition>().AsNoTracking().ToListAsync(Ct));
        transitions.Count.ShouldBe(FleetApiFixture.SeedVehicleCount);
        transitions.ShouldAllBe(t => t.Source == FleetSeeder.SeedSource && t.EventType == VehicleEventType.Located);
    }

    // ---- Helpers ----

    private static GeoPoint North(GeoPoint from, double metres) => new(from.Lat + (metres / MetresPerDegreeLat), from.Lon);

    private static GeoPoint East(GeoPoint from, double metres) =>
        new(from.Lat, from.Lon + (metres / (MetresPerDegreeLat * Math.Cos(from.Lat * Math.PI / 180))));

    /// <summary>Equirectangular approximation; plenty for a few kilometres.</summary>
    private static double DistanceM(GeoPoint a, GeoPoint b)
    {
        var north = (b.Lat - a.Lat) * MetresPerDegreeLat;
        var east = (b.Lon - a.Lon) * MetresPerDegreeLat * Math.Cos(a.Lat * Math.PI / 180);
        return Math.Sqrt((north * north) + (east * east));
    }

    private static string NearbyUrl(GeoPoint center, int radiusM) =>
        FormattableString.Invariant($"/vehicles/nearby?lat={center.Lat}&lon={center.Lon}&radiusM={radiusM}");

    private static async Task<NearbyVehiclesDto> GetNearbyAsync(HttpClient http, GeoPoint center, int radiusM)
    {
        var response = await http.GetAsync(NearbyUrl(center, radiusM), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<NearbyVehiclesDto>(Ct))!;
    }

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var http = fixture.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await SignInAsync(http));
        return http;
    }

    /// <summary>Registers a fresh rider through the Identity API and returns an access token.</summary>
    private static async Task<string> SignInAsync(HttpClient http)
    {
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await http.PostAsJsonAsync("/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await login.Content.ReadFromJsonAsync<TokenDto>(Ct))!.AccessToken;
    }

    private async Task SeedAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(Ct);
    }

    private async Task SeedWithAsync(IOptions<FleetSeedOptions> options)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<FleetSeeder>(scope.ServiceProvider, options).SeedAsync(Ct);
    }

    /// <summary>The device reports a position (battery 80 %); an unknown vehicle becomes available.</summary>
    private async Task<VehicleId> PlaceAsync(string code, GeoPoint location)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.SingleAsync(v => v.Code == code, Ct);
        vehicle.ReportLocation(location, batteryPct: 80, DateTimeOffset.UtcNow, Source).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        return vehicle.Id;
    }

    private async Task ApplyAsync(string code, VehicleEventType eventType)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        var vehicle = await db.Vehicles.SingleAsync(v => v.Code == code, Ct);
        vehicle.Apply(eventType, DateTimeOffset.UtcNow, Source).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task<T> QueryAsync<T>(Func<FleetDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<FleetDbContext>());
    }

    private sealed record TokenDto(string AccessToken);
}
