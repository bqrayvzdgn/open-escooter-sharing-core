using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Modules.Rentals.Domain;

internal sealed record RentalRequestedDomainEvent(RentalId RentalId, UserId UserId, VehicleId VehicleId, Guid PricingPlanId, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record UnlockRequestedDomainEvent(RentalId RentalId, VehicleId VehicleId, Guid CommandId, DateTimeOffset ExpiresAt, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record VehicleReservedDomainEvent(RentalId RentalId, VehicleId VehicleId, DateTimeOffset ExpiresAt, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// One rental and its state machine (ARCHITECTURE.md §8.1). The rule "one open rental per vehicle and per user" lives
/// here as <see cref="RentalStatuses.Open"/>; the database enforces it atomically with partial unique indexes (K6).
/// </summary>
internal sealed class Rental : AggregateRoot<RentalId>
{
    public const int MaxFailureReasonLength = 50;

    private readonly List<RentalCommand> _commands = [];

    /// <summary>For EF Core.</summary>
    private Rental()
        : base(default)
    {
        Currency = string.Empty;
    }

    private Rental(RentalId id, UserId userId, VehicleId vehicleId, PriceQuote quote, DateTimeOffset now)
        : base(id)
    {
        UserId = userId;
        VehicleId = vehicleId;
        Status = RentalStatus.PaymentPending;
        Mode = RentalMode.Instant;
        PricingPlanId = quote.PricingPlanId;
        QuotedUnlockFeeMinor = quote.UnlockFee.Minor;
        QuotedPerMinuteMinor = quote.PerMinute.Minor;
        Currency = quote.UnlockFee.Currency;
        RequestedAt = now;
    }

    public UserId UserId { get; private set; }

    public VehicleId VehicleId { get; private set; }

    public RentalStatus Status { get; private set; }

    public RentalMode Mode { get; private set; }

    public Guid PricingPlanId { get; private set; }

    /// <summary>Copied when the rental is requested: the price shown is the price paid, even if the plan changes (§10).</summary>
    public long QuotedUnlockFeeMinor { get; private set; }

    public long QuotedPerMinuteMinor { get; private set; }

    public string Currency { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public DateTimeOffset? UnlockRequestedAt { get; private set; }

    /// <summary>Without an unlock ack by then the rental fails (4.3, §9.2).</summary>
    public DateTimeOffset? UnlockDeadline { get; private set; }

    public string? FailureReason { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public IReadOnlyList<RentalCommand> Commands => _commands;

    public bool IsOpen => RentalStatuses.Open.Contains(Status);

    /// <summary>A rider asks for a vehicle; Billing is asked for the pre-authorization next.</summary>
    public static Rental Request(UserId userId, VehicleId vehicleId, PriceQuote quote, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var rental = new Rental(RentalId.New(), userId, vehicleId, quote, now);
        rental.Raise(new RentalRequestedDomainEvent(rental.Id, userId, vehicleId, quote.PricingPlanId, now));
        return rental;
    }

    /// <summary>
    /// The payment is held: send the unlock command and hold the vehicle. The command expires at the unlock
    /// deadline, so a scooter that comes back online later will not unlock for a rental that already failed.
    /// </summary>
    public Result ConfirmPayment(DateTimeOffset now, TimeSpan unlockTimeout)
    {
        if (Status != RentalStatus.PaymentPending)
        {
            return RentalErrors.InvalidTransition;
        }

        var deadline = now + unlockTimeout;
        var command = new RentalCommand(Guid.CreateVersion7(), DeviceCommandTypes.Unlock, now);
        _commands.Add(command);

        Status = RentalStatus.UnlockPending;
        UnlockRequestedAt = now;
        UnlockDeadline = deadline;

        Raise(new UnlockRequestedDomainEvent(Id, VehicleId, command.CommandId, deadline, now));
        Raise(new VehicleReservedDomainEvent(Id, VehicleId, deadline, now));
        return Result.Success();
    }

    /// <summary>No pre-authorization: the rental ends before anything happened to the vehicle.</summary>
    public Result CancelPayment(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != RentalStatus.PaymentPending)
        {
            return RentalErrors.InvalidTransition;
        }

        Status = RentalStatus.Cancelled;
        FailureReason = reason.Length <= MaxFailureReasonLength ? reason : reason[..MaxFailureReasonLength];
        EndedAt = now;
        return Result.Success();
    }
}
