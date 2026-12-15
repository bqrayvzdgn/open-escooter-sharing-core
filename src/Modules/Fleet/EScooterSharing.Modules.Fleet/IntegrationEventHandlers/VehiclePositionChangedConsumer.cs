using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Telemetry.Contracts.Vehicles;

namespace EScooterSharing.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>fleet.vehicle-position-changed</c>. Moves the vehicle to its reported position; <c>GET /vehicles/nearby</c>
/// reads it straight from PostgreSQL (ADR-008).
/// </summary>
/// <remarks>
/// If this message arrives twice, the Inbox skips the second copy. If an older position arrives after a newer one,
/// <c>Vehicle.ReportLocation</c> ignores it.
/// </remarks>
internal sealed partial class VehiclePositionChangedConsumer(
    FleetDbContext dbContext,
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

        var result = vehicle.ReportLocation(message.Location, message.BatteryPct, message.DeviceTs, Source);
        if (result.IsFailure)
        {
            LogRejected(logger, message.VehicleId, result.Error.Code);
            return;
        }

        await DbContext.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Position for unknown vehicle {VehicleId} ignored")]
    private static partial void LogUnknownVehicle(ILogger logger, Guid vehicleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Position for vehicle {VehicleId} rejected: {ErrorCode}")]
    private static partial void LogRejected(ILogger logger, Guid vehicleId, string errorCode);
}
