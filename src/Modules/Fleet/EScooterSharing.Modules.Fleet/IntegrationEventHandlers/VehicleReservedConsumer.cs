using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Rentals.Contracts;

namespace EScooterSharing.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>fleet.vehicle-reserved</c>. A rental holds the vehicle: MDS <c>reservation_start</c>, so it leaves the
/// map (the resulting <c>VehicleStateChanged</c> takes it out of Redis).
/// </summary>
/// <remarks>
/// If the vehicle is no longer available (it went into maintenance a moment after the rental was stored), the state
/// machine refuses and nothing changes: the narrow window ARCHITECTURE.md §9.1 accepts and documents. Twice the same
/// message: the Inbox skips it; the same rental under a new event id: the vehicle is already reserved, so the
/// transition is refused and logged.
/// </remarks>
internal sealed partial class VehicleReservedConsumer : IdempotentConsumer<VehicleReserved, FleetDbContext>
{
    private const string Source = "rentals";

    private readonly ILogger<VehicleReservedConsumer> _logger;

    public VehicleReservedConsumer(FleetDbContext dbContext, TimeProvider timeProvider, ILogger<VehicleReservedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _logger = logger;
    }

    protected override async Task HandleAsync(VehicleReserved message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var vehicleId = new VehicleId(message.VehicleId);
        var vehicle = await DbContext.Vehicles.SingleOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            LogUnknownVehicle(_logger, message.VehicleId, message.RentalId);
            return;
        }

        var result = vehicle.Apply(VehicleEventType.ReservationStart, message.OccurredAt, Source, message.RentalId);
        if (result.IsFailure)
        {
            LogNotReservable(_logger, message.VehicleId, vehicle.State, message.RentalId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reservation for unknown vehicle {VehicleId} (rental {RentalId}) ignored")]
    private static partial void LogUnknownVehicle(ILogger logger, Guid vehicleId, Guid rentalId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vehicle {VehicleId} is {State} and cannot be reserved for rental {RentalId}")]
    private static partial void LogNotReservable(ILogger logger, Guid vehicleId, VehicleState state, Guid rentalId);
}
