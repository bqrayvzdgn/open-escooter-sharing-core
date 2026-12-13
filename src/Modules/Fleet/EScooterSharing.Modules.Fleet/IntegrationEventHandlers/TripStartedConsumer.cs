using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Rentals.Contracts;

namespace EScooterSharing.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Queue: <c>fleet.trip-started</c>. The scooter unlocked for a rental: MDS <c>trip_start</c>, the vehicle is <c>on_trip</c> (§8.2).
/// </summary>
/// <remarks>
/// Twice the same message: the Inbox skips it. The same rental under a new event id: the vehicle has already moved on,
/// the state machine refuses the transition and it is logged; nothing changes.
/// </remarks>
internal sealed partial class TripStartedConsumer : IdempotentConsumer<TripStarted, FleetDbContext>
{
    private const string Source = "rentals";

    private readonly ILogger<TripStartedConsumer> _logger;

    public TripStartedConsumer(FleetDbContext dbContext, TimeProvider timeProvider, ILogger<TripStartedConsumer> logger)
        : base(dbContext, timeProvider, logger)
    {
        _logger = logger;
    }

    protected override async Task HandleAsync(TripStarted message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var vehicleId = new VehicleId(message.VehicleId);
        var vehicle = await DbContext.Vehicles.SingleOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            LogUnknownVehicle(_logger, message.VehicleId, message.RentalId);
            return;
        }

        var result = vehicle.Apply(VehicleEventType.TripStart, message.OccurredAt, Source, message.RentalId);
        if (result.IsFailure)
        {
            LogRefused(_logger, message.VehicleId, vehicle.State, message.RentalId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "TripStarted for unknown vehicle {VehicleId} (rental {RentalId}) ignored")]
    private static partial void LogUnknownVehicle(ILogger logger, Guid vehicleId, Guid rentalId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vehicle {VehicleId} is {State}; TripStarted for rental {RentalId} changes nothing")]
    private static partial void LogRefused(ILogger logger, Guid vehicleId, VehicleState state, Guid rentalId);
}
