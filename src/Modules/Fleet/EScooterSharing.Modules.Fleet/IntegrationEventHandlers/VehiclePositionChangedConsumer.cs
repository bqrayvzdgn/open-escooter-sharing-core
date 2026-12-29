using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Infrastructure.Geo;
using EScooterSharing.Telemetry.Contracts.Vehicles;

namespace EScooterSharing.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Kuyruk: <c>fleet.vehicle-position-changed</c>. Aracı bildirilen konuma taşır ve Redis'teki "yakındakiler"
/// haritasını güncel tutar (§12, K20).
/// </summary>
/// <remarks>
/// Bu mesaj iki kez gelirse Inbox ikinci kopyayı atlar. Eski bir konum yenisinden sonra gelirse
/// <c>Vehicle.ReportLocation</c> onu yok sayar; projeksiyon da event'i değil satırı okuduğu için Redis sonunda
/// her zaman veritabanıyla aynı olur.
/// </remarks>
internal sealed partial class VehiclePositionChangedConsumer(
    FleetDbContext dbContext,
    VehicleGeoProjection projection,
    TimeProvider timeProvider,
    ILogger<VehiclePositionChangedConsumer> logger)
    : IdempotentConsumer<VehiclePositionChanged, FleetDbContext>(dbContext, timeProvider, logger)
{
    private const string Source = "telemetry";

    protected override async Task HandleAsync(VehiclePositionChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var vehicleId = new VehicleId(message.VehicleId);
        var vehicle = await DbContext.Vehicles.SingleOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            LogUnknownVehicle(logger, message.VehicleId);
            return;
        }

        var fix = message is { Epoch: { } epoch, Seq: { } seq }
            ? new DeviceFix(epoch, seq, IsLocked: !message.IsOnTrip, message.AccuracyM)
            : null;
        var result = vehicle.ReportLocation(message.Location, message.BatteryPct, message.DeviceTs, Source, fix);
        if (result.IsFailure)
        {
            LogRejected(logger, message.VehicleId, result.Error.Code);
            return;
        }

        // Projeksiyon yeni satırı okusun diye açık transaction içinde kaydet; Redis hatası exception fırlatır, her şey
        // geri alınır ve MassTransit tekrar dener.
        await DbContext.SaveChangesAsync(cancellationToken);
        await projection.ProjectAsync(vehicleId, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Position for unknown vehicle {VehicleId} ignored")]
    private static partial void LogUnknownVehicle(ILogger logger, Guid vehicleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Position for vehicle {VehicleId} rejected: {ErrorCode}")]
    private static partial void LogRejected(ILogger logger, Guid vehicleId, string errorCode);
}
