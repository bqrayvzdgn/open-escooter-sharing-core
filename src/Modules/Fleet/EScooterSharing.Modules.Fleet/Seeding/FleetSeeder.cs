using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;

namespace EScooterSharing.Modules.Fleet.Seeding;

/// <summary>
/// Boş bir geliştirme veritabanını bir araç tipi ve <see cref="FleetSeedOptions.VehicleCount"/> adet araçla
/// (<c>KDK-0001</c>, <c>KDK-0002</c> ...) doldurur. Araçlar gerçek bir kayıttaki gibi <see cref="Vehicle.Register"/>
/// ile oluşturulur, böylece her biri Outbox üzerinden <see cref="VehicleRegistered"/> yayınlar.
/// </summary>
/// <remarks>
/// Tekrar ve aynı anda birden çok instance'tan çalıştırmak güvenlidir: yalnızca eksik kodlar eklenir; iki instance
/// aynı kod için yarışırsa unique index bir INSERT'in kazanmasını sağlar, diğeri o aracı atlar.
/// </remarks>
internal sealed partial class FleetSeeder(
    FleetDbContext db,
    IOptions<FleetSeedOptions> options,
    TimeProvider timeProvider,
    ILogger<FleetSeeder> logger)
{
    public const string VehicleTypeCode = "scooter_standing";

    /// <summary>Seed'in durum geçişlerinde <c>vehicle_state_history</c>'ye kaynak olarak yazılır.</summary>
    public const string SeedSource = "seed";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var vehicleTypeId = await EnsureVehicleTypeAsync(settings, cancellationToken);

        var wantedCodes = Enumerable.Range(1, settings.VehicleCount)
            .Select(number => string.Create(CultureInfo.InvariantCulture, $"{settings.VehicleCodePrefix}-{number:D4}"))
            .ToList();
        var existingCodes = await db.Vehicles.AsNoTracking()
            .Where(v => wantedCodes.Contains(v.Code))
            .Select(v => v.Code)
            .ToListAsync(cancellationToken);

        var added = 0;
        foreach (var code in wantedCodes.Except(existingCodes))
        {
            var vehicle = Expect(Vehicle.Register(code, vehicleTypeId, timeProvider.GetUtcNow()));
            if (await TryInsertAsync(vehicle, cancellationToken))
            {
                added++;
            }
        }

        FleetTelemetry.VehiclesRegistered.Add(added);
        LogSeeded(logger, added, settings.VehicleCount);

        if (settings.PlaceVehicles)
        {
            await PlaceUnplacedVehiclesAsync(settings, wantedCodes, cancellationToken);
        }
    }

    /// <summary>
    /// Hiç konum bildirmemiş her seed aracına, ayarlanan alanın içinde bir konum verir. 1.4 adımından önce seed
    /// edilmiş, araçlarının henüz konumu olmayan veritabanlarını da kapsar.
    /// </summary>
    private async Task PlaceUnplacedVehiclesAsync(FleetSeedOptions settings, List<string> wantedCodes, CancellationToken cancellationToken)
    {
        var unplaced = await db.Vehicles
            .Where(v => wantedCodes.Contains(v.Code) && v.LastLocation == null)
            .ToListAsync(cancellationToken);
        if (unplaced.Count == 0)
        {
            return;
        }

        var center = new GeoPoint(settings.CenterLat, settings.CenterLon);
        foreach (var vehicle in unplaced)
        {
            var number = wantedCodes.IndexOf(vehicle.Code) + 1;
            var location = SeedLayout.Spread(center, settings.SpreadM, number, wantedCodes.Count);
            Expect(vehicle.ReportLocation(location, SeedLayout.Battery(number), timeProvider.GetUtcNow(), SeedSource));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            LogPlaced(logger, unplaced.Count);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Onları önce başka bir instance yerleştirdi (xmin bizden habersiz değişti); onun konumları da aynı derecede iyi.
            db.ChangeTracker.Clear();
        }
    }

    private async Task<VehicleTypeId> EnsureVehicleTypeAsync(FleetSeedOptions settings, CancellationToken cancellationToken)
    {
        var existing = await FindVehicleTypeIdAsync(cancellationToken);
        if (existing is { } id)
        {
            return id;
        }

        var vehicleType = Expect(VehicleType.Create(VehicleTypeCode, VehicleFormFactor.ScooterStanding, VehiclePropulsion.Electric, settings.MaxRangeM));
        if (await TryInsertAsync(vehicleType, cancellationToken))
        {
            return vehicleType.Id;
        }

        // Başka bir instance az önce ekledi; onunkini kullan.
        return await FindVehicleTypeIdAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Vehicle type '{VehicleTypeCode}' vanished right after a unique violation.");
    }

    private async Task<VehicleTypeId?> FindVehicleTypeIdAsync(CancellationToken cancellationToken)
    {
        var ids = await db.VehicleTypes.AsNoTracking()
            .Where(t => t.Code == VehicleTypeCode)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
        return ids.Count == 0 ? null : ids[0];
    }

    /// <summary>
    /// Her <c>SaveChanges</c> tek satır yazar, böylece yarışı kaybetmek yalnızca o satıra mal olur. Unique ihlalinde
    /// başarısız entity (ve Outbox mesajı) change tracker'dan çıkarılır; onun için hiçbir şey commit edilmemiştir.
    /// </summary>
    private async Task<bool> TryInsertAsync(object entity, CancellationToken cancellationToken)
    {
        db.Add(entity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>Ayarlar açılışta doğrulanır; burada domain'in reddetmesi bir programlama hatası demektir.</summary>
    private static T Expect<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"Seed data was rejected by the domain: {result.Error.Code}.");

    private static void Expect(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"Seed data was rejected by the domain: {result.Error.Code}.");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Fleet seed added {Added} of {Wanted} vehicles")]
    private static partial void LogSeeded(ILogger logger, int added, int wanted);

    [LoggerMessage(Level = LogLevel.Information, Message = "Fleet seed placed {Count} vehicles on the map")]
    private static partial void LogPlaced(ILogger logger, int count);
}
