using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.Modules.Zones.Contracts;

namespace EScooterSharing.Modules.Rentals.Features.EndRental;

/// <summary>
/// <c>POST /rentals/{id}/end</c> (04 §6.2, ADR-016). The parking rules are checked only against a recent position; an
/// old one neither blocks the rider nor counts as proof, so the ride ends and is marked unverified.
/// </summary>
internal sealed partial class EndRentalHandler(
    RentalsDbContext db,
    IFleetModuleApi fleet,
    IZonesModuleApi zones,
    IOptions<RentalsOptions> options,
    TimeProvider timeProvider,
    ILogger<EndRentalHandler> logger)
{
    public async Task<Result<RentalResponse>> HandleAsync(UserId userId, RentalId rentalId, CancellationToken cancellationToken)
    {
        var rental = await LoadAsync(userId, rentalId, cancellationToken);
        if (rental is null)
        {
            return RentalErrors.RentalNotFound;
        }

        var now = timeProvider.GetUtcNow();
        if (AlreadyEnded(rental))
        {
            return RentalResponse.From(rental, now);
        }

        if (rental.Status != RentalStatus.Active)
        {
            return RentalErrors.InvalidTransition;
        }

        var settings = options.Value;
        var vehicle = await fleet.GetVehicleAsync(rental.VehicleId, cancellationToken);
        var verified = false;
        if (vehicle is { LastLocation: { } location, LastSeenAt: { } seenAt } && now - seenAt <= settings.PositionMaxAge)
        {
            var zone = await zones.EvaluateAsync(location, vehicle.AccuracyM ?? 0, vehicle.VehicleTypeId, cancellationToken);
            if (!zone.RideEndAllowed)
            {
                return RentalErrors.RideEndNotAllowed;
            }

            verified = true;
        }

        var result = rental.RequestEnd(verified, now, settings.EndLockWait, settings.EndLockCommandTtl);
        if (result.IsFailure)
        {
            return result.Error!;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The rider pressed twice and the other request got there first (xmin): answer with what it did.
            db.ChangeTracker.Clear();
            var current = await LoadAsync(userId, rentalId, cancellationToken);
            return current is not null && AlreadyEnded(current)
                ? RentalResponse.From(current, now)
                : RentalErrors.InvalidTransition;
        }

        if (!verified)
        {
            RentalsTelemetry.UnverifiedEnds.Add(1);
        }

        LogEndRequested(logger, rental.Id.Value, verified);
        return RentalResponse.From(rental, now);
    }

    private static bool AlreadyEnded(Rental rental) => rental.Status is RentalStatus.Ending or RentalStatus.Completed;

    private Task<Rental?> LoadAsync(UserId userId, RentalId rentalId, CancellationToken cancellationToken) =>
        db.Rentals.SingleOrDefaultAsync(r => r.Id == rentalId && r.UserId == userId, cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} is ending; location verified: {LocationVerified}")]
    private static partial void LogEndRequested(ILogger logger, Guid rentalId, bool locationVerified);
}
