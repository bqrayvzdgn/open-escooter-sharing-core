using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using EScooterSharing.Telemetry.Devices;
using EScooterSharing.Telemetry.Infrastructure;

namespace EScooterSharing.Telemetry.Ingestion;

/// <summary>
/// Writes one batch: the history rows, each device's newest <c>(epoch, seq)</c> and the throttled
/// <c>VehiclePositionChanged</c> events (Outbox), all in one transaction.
/// </summary>
internal sealed partial class TelemetryBatchPersister(
    TelemetryDbContext db,
    IOptions<IngestionOptions> options,
    ILogger<TelemetryBatchPersister> logger)
{
    public async Task PersistAsync(IReadOnlyList<IngestedTelemetry> batch, CancellationToken cancellationToken)
    {
        var policy = new PositionPublishPolicy(options.Value.TripPublishInterval, options.Value.ParkedMoveThresholdM);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var inserted = await TelemetryPointsTable.InsertAsync(db, batch, cancellationToken);
        TelemetryService.PointsStored.Add(inserted);
        TelemetryService.Duplicates.Add(batch.Count - inserted);

        var vehicleIds = batch.Select(b => b.VehicleId).Distinct().ToList();
        var devices = await db.Devices.Where(d => vehicleIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, cancellationToken);

        // Apply in device order so the throttle sees positions in the order the scooter produced them.
        foreach (var message in batch.OrderBy(b => b.Payload.Epoch).ThenBy(b => b.Payload.Seq))
        {
            if (!devices.TryGetValue(message.VehicleId, out var device))
            {
                // The broker only lets provisioned devices in, so this is a device deleted since; keep its history.
                LogUnknownDevice(logger, message.VehicleId);
                continue;
            }

            device.RecordTelemetry(ToReading(message), policy);
        }

        // The interceptor turns the devices' DevicePositionReported events into Outbox rows within this transaction.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static TelemetryReading ToReading(IngestedTelemetry message)
    {
        var p = message.Payload;
        return new TelemetryReading(p.Epoch, p.Seq, p.Ts.ToUniversalTime(), p.Lat, p.Lon, p.AccM, p.SpeedKph, p.BatteryPct, p.Locked);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telemetry from unknown device {VehicleId}; stored in history only")]
    private static partial void LogUnknownDevice(ILogger logger, Guid vehicleId);
}
