extern alias api;
extern alias simulator;
extern alias viewer;

using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using simulator::EScooterSharing.Simulator.Devices;
using EScooterSharing.Telemetry.Contracts.Devices;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.EndToEndTests;

/// <summary>
/// The whole system as it runs in Docker Compose, in one process: the monolith and the Telemetry service, each with
/// its own database, against real PostgreSQL, RabbitMQ, Redis and Mosquitto. Nothing is faked between them; the only
/// scooter is a real <see cref="ScooterDevice"/> from the simulator.
/// </summary>
public sealed class SystemFixture : IAsyncLifetime
{
    /// <summary>Inside the Kadıköy service area, where a ride may start and end.</summary>
    public const double ParkedLat = 41.0000;
    public const double ParkedLon = 29.0400;

    private const string ProvisioningSecret = "end-to-end-test-provisioning-secret-0123456789";

    private readonly InfrastructureFixture _infrastructure = new();
    private readonly MosquittoContainer _mosquitto = new();
    private TelemetryHost? _telemetry;
    private ApiHost? _api;
    private FlowViewerHost? _viewer;

    public HttpClient CreateApiClient() => _api!.CreateClient();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_infrastructure.InitializeAsync().AsTask(), _mosquitto.StartAsync());
        var telemetryDatabase = await CreateTelemetryDatabaseAsync();

        // Telemetry first, and only once its queues exist: the API's seed announces the vehicle as soon as it starts,
        // and an event published before the queue is declared reaches nobody.
        _telemetry = new TelemetryHost(Settings(telemetryDatabase, new()
        {
            ["Mqtt:Host"] = _mosquitto.Host,
            ["Mqtt:Port"] = _mosquitto.Port.ToString(CultureInfo.InvariantCulture),
            ["Mqtt:AdminUsername"] = MosquittoContainer.AdminUsername,
            ["Mqtt:AdminPassword"] = MosquittoContainer.AdminPassword,
            ["Mqtt:ServiceUsername"] = "telemetry",
            ["Mqtt:ServicePassword"] = "end-to-end-test-telemetry-password",
            ["Devices:ProvisioningSecret"] = ProvisioningSecret,
            // Production asks a moving scooter again after 5 s; no need to wait that long here.
            ["Telemetry:Commands:MovingRetryInterval"] = "00:00:01",
        }));
        using var telemetryClient = _telemetry.CreateClient();
        await Eventually.UntilAsync(
            async ct => (await telemetryClient.GetAsync(new Uri("/health", UriKind.Relative), ct)).StatusCode,
            status => status == HttpStatusCode.OK,
            CancellationToken.None,
            because: "Telemetry should be connected to the bus and the broker");

        _api = new ApiHost(Settings(_infrastructure.PostgresConnectionString, new()
        {
            ["Auth:Jwt:SigningKey"] = "end-to-end-test-signing-key-0123456789abcdef",
            ["Fleet:Seed:Enabled"] = "true",
            ["Fleet:Seed:VehicleCount"] = "1",
            ["Fleet:Seed:PlaceVehicles"] = "false",
            ["Zones:Seed:Enabled"] = "true",
            ["Billing:Seed:Enabled"] = "true",
        }));
        _ = _api.Services;
    }

    /// <summary>Starts the flow viewer next to the system; its <c>/api</c> calls go to the in-memory API.</summary>
    public HttpClient CreateFlowViewerClient()
    {
        _viewer ??= new FlowViewerHost(
            Settings(_infrastructure.PostgresConnectionString, new()
            {
                ["FlowViewer:ApiBaseUrl"] = "http://api/",
                ["FlowViewer:MqttHost"] = _mosquitto.Host,
                ["FlowViewer:MqttPort"] = _mosquitto.Port.ToString(CultureInfo.InvariantCulture),
                ["FlowViewer:MqttAdminUsername"] = MosquittoContainer.AdminUsername,
                ["FlowViewer:MqttAdminPassword"] = MosquittoContainer.AdminPassword,
                ["FlowViewer:ReconnectDelay"] = "00:00:00.500",
            }),
            () => _api!.Server.CreateHandler());
        return _viewer.CreateClient();
    }

    /// <summary>Waits until Telemetry has registered the seeded vehicle at the broker, then switches its scooter on.</summary>
    public async Task<ScooterDevice> StartScooterAsync(CancellationToken cancellationToken)
    {
        using var http = _telemetry!.CreateClient();
        var devices = await Eventually.UntilAsync(
            ct => http.GetStringAsync(new Uri("/devices", UriKind.Relative), ct),
            body => body.Contains("vehicleId", StringComparison.Ordinal),
            cancellationToken,
            because: "Telemetry should provision the vehicle the API registered");
        var vehicleId = System.Text.Json.JsonDocument.Parse(devices).RootElement.GetProperty("devices")[0].GetProperty("vehicleId").GetGuid();

        var scooter = new ScooterDevice(
            new DeviceState { VehicleId = vehicleId, Epoch = 1, Lat = ParkedLat, Lon = ParkedLon, BatteryPct = 90 },
            DeviceCredentials.DerivePassword(ProvisioningSecret, vehicleId),
            new ScooterDeviceOptions
            {
                MqttHost = _mosquitto.Host,
                MqttPort = _mosquitto.Port,
                ParkedInterval = TimeSpan.FromSeconds(1),
                TripInterval = TimeSpan.FromMilliseconds(500),
                ReconnectDelay = TimeSpan.FromMilliseconds(500),
            },
            TimeProvider.System,
            NullLogger<ScooterDevice>.Instance);
        scooter.Start();
        return scooter;
    }

    public async ValueTask DisposeAsync()
    {
        if (_viewer is not null)
        {
            await _viewer.DisposeAsync();
        }

        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        if (_telemetry is not null)
        {
            await _telemetry.DisposeAsync();
        }

        await _mosquitto.DisposeAsync();
        await _infrastructure.DisposeAsync();
    }

    private Dictionary<string, string> Settings(string database, Dictionary<string, string> own)
    {
        own["ConnectionStrings:Postgres"] = database;
        own["ConnectionStrings:RabbitMq"] = _infrastructure.RabbitMqConnectionString;
        own["ConnectionStrings:Redis"] = _infrastructure.RedisConnectionString;
        return own;
    }

    /// <summary>The second database of deploy/postgres/init.sql.</summary>
    private async Task<string> CreateTelemetryDatabaseAsync()
    {
        await using (var connection = new NpgsqlConnection(_infrastructure.PostgresConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand("CREATE DATABASE telemetry", connection);
            await create.ExecuteNonQueryAsync();
        }

        var telemetry = new NpgsqlConnectionStringBuilder(_infrastructure.PostgresConnectionString) { Database = "telemetry" }.ConnectionString;
        await using var database = new NpgsqlConnection(telemetry);
        await database.OpenAsync();
        await using var extension = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS postgis", database);
        await extension.ExecuteNonQueryAsync();
        return telemetry;
    }

    private sealed class ApiHost(Dictionary<string, string> settings) : WebApplicationFactory<api::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => Apply(builder, settings);
    }

    private sealed class TelemetryHost(Dictionary<string, string> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => Apply(builder, settings);
    }

    private sealed class FlowViewerHost(Dictionary<string, string> settings, Func<HttpMessageHandler> api)
        : WebApplicationFactory<viewer::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Apply(builder, settings);
            builder.ConfigureTestServices(services =>
                services.AddHttpClient("ApiForwarder").ConfigurePrimaryHttpMessageHandler(api));
        }
    }

    private static void Apply(IWebHostBuilder builder, Dictionary<string, string> settings)
    {
        // "Testing" keeps appsettings.Development.json (with its local-machine connection strings) out of the way.
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }
    }
}
