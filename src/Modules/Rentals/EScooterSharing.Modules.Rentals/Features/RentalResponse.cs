using EScooterSharing.Modules.Rentals.Domain;

namespace EScooterSharing.Modules.Rentals.Features;

/// <summary>What the rider sees of a rental; <c>status</c> is snake_case (<c>payment_pending</c>, <c>unlock_pending</c> ...).</summary>
internal sealed record RentalResponse(
    Guid Id,
    Guid VehicleId,
    RentalStatus Status,
    RentalMode Mode,
    long QuotedUnlockFeeMinor,
    long QuotedPerMinuteMinor,
    string Currency,
    DateTimeOffset RequestedAt,
    DateTimeOffset? UnlockDeadline,
    string? FailureReason,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    long? DurationSeconds,
    long? EstimatedFeeMinor,
    bool? LocationVerified,
    bool? LockConfirmed)
{
    public static RentalResponse From(Rental rental, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rental);
        var estimate = rental.Estimate(now);
        return new RentalResponse(
            rental.Id.Value,
            rental.VehicleId.Value,
            rental.Status,
            rental.Mode,
            rental.QuotedUnlockFeeMinor,
            rental.QuotedPerMinuteMinor,
            rental.Currency,
            rental.RequestedAt,
            rental.UnlockDeadline,
            rental.FailureReason,
            rental.StartedAt,
            rental.EndedAt,
            estimate?.DurationSeconds,
            estimate?.FeeMinor,
            rental.LocationVerified,
            rental.Status is RentalStatus.Ending or RentalStatus.Completed ? rental.LockConfirmedAt is not null : null);
    }
}
