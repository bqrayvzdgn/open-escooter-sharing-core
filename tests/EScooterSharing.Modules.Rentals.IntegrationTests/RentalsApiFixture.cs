using System.Collections.Concurrent;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Zones.Contracts;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary>
/// The whole monolith in memory against real PostgreSQL, RabbitMQ and Redis: a rental crosses Fleet, Zones, Billing
/// and Rentals exactly as in production. The dev seeds run: the Kadıköy zones, the default price plan and
/// <see cref="VehicleCount"/> vehicles that have not reported a position yet.
/// </summary>
/// <remarks>
/// Seeded data is not reset between tests (the seeds run once at startup), so each test takes vehicles of its own
/// with <see cref="TakeVehicleAsync"/> and signs up riders of its own.
/// </remarks>
public sealed class RentalsApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const int VehicleCount = 100;

    /// <summary>Inside the Kadıköy service area only: rides may start here.</summary>
    public static readonly GeoPoint StartAllowed = new(41.0000, 29.0400);

    /// <summary>The middle of the "Rıhtım" zone, where every ride is forbidden.</summary>
    public static readonly GeoPoint StartForbidden = new(40.9925, 29.0235);

    private readonly InfrastructureFixture _infrastructure = new();
    private readonly ConcurrentQueue<Guid> _freeVehicles = new();

    public string PostgresConnectionString => _infrastructure.PostgresConnectionString;

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _infrastructure.InitializeAsync();
        _ = Services;
        var ct = CancellationToken.None;

        var ids = await Eventually.UntilAsync(_ => SeededVehicleIdsAsync(ct), list => list.Count == VehicleCount, ct, because: "the Fleet seed should register the vehicles");
        foreach (var id in ids)
        {
            _freeVehicles.Enqueue(id);
        }

        await using var scope = Services.CreateAsyncScope();
        var zones = scope.ServiceProvider.GetRequiredService<IZonesModuleApi>();
        var billing = scope.ServiceProvider.GetRequiredService<IBillingModuleApi>();
        var anyType = new VehicleTypeId(Guid.CreateVersion7());
        await Eventually.UntilAsync(_ => zones.EvaluateAsync(StartAllowed, 0, anyType, ct), e => e.Source == ZoneRuleSource.Zone, ct, because: "the zone seed should import Kadıköy");
        await Eventually.UntilAsync(_ => billing.GetQuoteAsync(anyType, ct), q => q is not null, ct, because: "the Billing seed should add the default plan");
    }

    /// <summary>A vehicle no earlier test touched, reported at <paramref name="location"/> and therefore available.</summary>
    public async Task<Guid> TakeVehicleAsync(GeoPoint location, CancellationToken cancellationToken)
    {
        if (!_freeVehicles.TryDequeue(out var vehicleId))
        {
            throw new InvalidOperationException($"All {VehicleCount} seeded vehicles are used; raise {nameof(VehicleCount)}.");
        }

        await MoveVehicleAsync(vehicleId, location, cancellationToken);
        return vehicleId;
    }

    /// <summary>A position report as Telemetry would publish it; the first one makes the vehicle available.</summary>
    public async Task MoveVehicleAsync(Guid vehicleId, GeoPoint location, CancellationToken cancellationToken)
    {
        await Services.GetRequiredService<IBus>().Publish(
            new Telemetry.Contracts.Vehicles.VehiclePositionChanged
            {
                VehicleId = vehicleId,
                Location = location,
                AccuracyM = 5,
                SpeedKph = 0,
                BatteryPct = 80,
                DeviceTs = TimeProvider.System.GetUtcNow(),
                IsOnTrip = false,
                OccurredAt = TimeProvider.System.GetUtcNow(),
            },
            cancellationToken);

        await Eventually.UntilAsync(
            _ => GetVehicleAsync(vehicleId, cancellationToken),
            v => v is { IsAvailable: true } && v.LastLocation == location,
            cancellationToken,
            because: "Fleet should record the position");
    }

    /// <summary>Fleet's allocation rows of one rental, as "phase/open" or "phase/released".</summary>
    public async Task<List<string>> AllocationsOfAsync(Guid rentalId, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(PostgresConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT phase || CASE WHEN released_at IS NULL THEN '/open' ELSE '/released' END FROM fleet.vehicle_allocations WHERE owner_id = @id", connection);
        command.Parameters.AddWithValue("id", rentalId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    public async Task<VehicleSnapshot?> GetVehicleAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFleetModuleApi>().GetVehicleAsync(new VehicleId(vehicleId), cancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _infrastructure.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", _infrastructure.PostgresConnectionString);
        builder.UseSetting("ConnectionStrings:RabbitMq", _infrastructure.RabbitMqConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", _infrastructure.RedisConnectionString);
        builder.UseSetting("Auth:Jwt:SigningKey", "integration-test-signing-key-0123456789abcdef");
        builder.UseSetting("Fleet:Seed:Enabled", "true");
        builder.UseSetting("Fleet:Seed:VehicleCount", VehicleCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Fleet:Seed:PlaceVehicles", "false");
        builder.UseSetting("Zones:Seed:Enabled", "true");
        builder.UseSetting("Billing:Seed:Enabled", "true");
        builder.UseSetting("Billing:FakeProvider:Latency", "00:00:00");

        // The longest allowed unlock timeout, so the hosted sweeper never fires on its own during a test: the unlock
        // tests decide "now" themselves through UnlockTimeoutSweeper.SweepOnceAsync (K33).
        builder.UseSetting("Rentals:UnlockTimeout", "00:05:00");
        // As with the unlock: the tests run the end sweeper themselves, with their own "now".
        builder.UseSetting("Rentals:EndLockWait", "00:05:00");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ConsumedCounter>();
            services.AddConsumeObserver<ConsumedCounter>(sp => sp.GetRequiredService<ConsumedCounter>());
        });
    }

    private async Task<List<Guid>> SeededVehicleIdsAsync(CancellationToken cancellationToken)
    {
        // The test reads Fleet's table directly only to learn the seeded IDs; production code never crosses schemas.
        await using var connection = new NpgsqlConnection(PostgresConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var exists = new NpgsqlCommand("SELECT to_regclass('fleet.vehicles') IS NOT NULL", connection);
        if (await exists.ExecuteScalarAsync(cancellationToken) is not true)
        {
            return [];
        }

        await using var command = new NpgsqlCommand("SELECT id FROM fleet.vehicles ORDER BY code", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var ids = new List<Guid>();
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}

/// <summary>All Rentals tests share one running host (and therefore one set of containers).</summary>
[CollectionDefinition(Name)]
public sealed class RentalsApiTestGroup : ICollectionFixture<RentalsApiFixture>
{
    public const string Name = "RentalsApi";
}

/// <summary>Counts finished consume attempts per message type, including copies the Inbox skipped.</summary>
internal sealed class ConsumedCounter : IConsumeObserver
{
    private readonly ConcurrentDictionary<Type, int> _counts = new();

    public int Of<T>() => _counts.GetValueOrDefault(typeof(T));

    public Task PreConsume<T>(ConsumeContext<T> context)
        where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context)
        where T : class
    {
        _counts.AddOrUpdate(typeof(T), 1, (_, count) => count + 1);
        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception)
        where T : class => Task.CompletedTask;
}
