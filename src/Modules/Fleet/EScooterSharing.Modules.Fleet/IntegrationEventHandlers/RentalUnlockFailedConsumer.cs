using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Rentals.Contracts;

namespace EScooterSharing.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>fleet.rental-unlock-failed</c>. The rental did not unlock: MDS <c>reservation_cancel</c> puts the vehicle back on the map (§9.2).
/// </summary>
/// <remarks>
/// Twice the same message: the Inbox skips it. The same rental under a new event id: the vehicle has already moved on,
/// the state machine refuses the transition and it is logged; nothing changes.
/// </remarks>
internal sealed partial class RentalUnlockFailedConsumer : IdempotentConsumer<RentalUnlockFailed, FleetDbContext>
{
    private const string Source = "rentals";

    private readonly ILogger<RentalUnlockFailedConsumer> _logger;

    public RentalUnlockFailedConsumer(FleetDbContext dbContext, TimeProvider timeProvider, ILogger<RentalUnlockFailedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _logger = logger;
    }

    protected override async Task HandleAsync(RentalUnlockFailed message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var vehicleId = new VehicleId(message.VehicleId);
        var vehicle = await DbContext.Vehicles.SingleOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            LogUnknownVehicle(_logger, message.VehicleId, message.RentalId);
            return;
        }

        var result = vehicle.Apply(VehicleEventType.ReservationCancel, message.OccurredAt, Source, message.RentalId);
        if (result.IsFailure)
        {
            LogRefused(_logger, message.VehicleId, vehicle.State, message.RentalId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "RentalUnlockFailed for unknown vehicle {VehicleId} (rental {RentalId}) ignored")]
    private static partial void LogUnknownVehicle(ILogger logger, Guid vehicleId, Guid rentalId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vehicle {VehicleId} is {State}; RentalUnlockFailed for rental {RentalId} changes nothing")]
    private static partial void LogRefused(ILogger logger, Guid vehicleId, VehicleState state, Guid rentalId);
}
