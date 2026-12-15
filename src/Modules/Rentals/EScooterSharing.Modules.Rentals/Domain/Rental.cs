using System.Text.Json;
using EScooterSharing.BuildingBlocks.Contracts;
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

internal sealed record TripStartedDomainEvent(RentalId RentalId, VehicleId VehicleId, UserId UserId, DateTimeOffset StartedAt, GeoPoint? StartLocation, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record RentalUnlockFailedDomainEvent(RentalId RentalId, VehicleId VehicleId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record LockRequestedDomainEvent(RentalId RentalId, VehicleId VehicleId, Guid CommandId, DateTimeOffset ExpiresAt, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// One rental and its state machine (ARCHITECTURE.md §8.1). The rule "one open rental per vehicle and per user" lives
/// here as <see cref="RentalStatuses.Open"/>; the database enforces it atomically with partial unique indexes (K6).
/// </summary>
internal sealed class Rental : AggregateRoot<RentalId>
{
    public const int MaxFailureReasonLength = 50;

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    private readonly List<RentalCommand> _commands = [];
    private readonly List<RentalEvent> _events = [];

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

    /// <summary>When the scooter confirmed the unlock: the ride (and, later, the per-minute price) starts here.</summary>
    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// When the compensating lock was sent after a late unlock ack (§9.2.6). Setting it also changes the rental's row,
    /// so <c>xmin</c> makes two late acks racing each other send one lock, not two.
    /// </summary>
    public DateTimeOffset? CompensatedAt { get; private set; }

    public IReadOnlyList<RentalCommand> Commands => _commands;

    /// <summary>The audit trail (<c>rental_events</c>), oldest first.</summary>
    public IReadOnlyList<RentalEvent> Events => _events;

    public bool IsOpen => RentalStatuses.Open.Contains(Status);

    /// <summary>A rider asks for a vehicle; Billing is asked for the pre-authorization next.</summary>
    public static Rental Request(UserId userId, VehicleId vehicleId, PriceQuote quote, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var rental = new Rental(RentalId.New(), userId, vehicleId, quote, now);
        rental.Raise(new RentalRequestedDomainEvent(rental.Id, userId, vehicleId, quote.PricingPlanId, now));
        rental.Record(RentalEventTypes.Requested, new { pricingPlanId = quote.PricingPlanId }, now);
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
        Record(RentalEventTypes.PaymentConfirmed, new { unlockCommandId = command.CommandId, unlockDeadline = deadline }, now);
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
        FailureReason = Truncate(reason);
        EndedAt = now;
        Record(RentalEventTypes.PaymentCancelled, new { reason = FailureReason }, now);
        return Result.Success();
    }

    /// <summary>
    /// The scooter confirmed the unlock in time: the ride starts (§8.2). <paramref name="startLocation"/> is the vehicle's
    /// last known position (the ack carries none); null when Fleet does not know it.
    /// </summary>
    public Result ConfirmUnlock(Guid commandId, GeoPoint? startLocation, DateTimeOffset now)
    {
        var command = _commands.Find(c => c.CommandId == commandId && c.IsUnlock);
        if (command is null)
        {
            return RentalErrors.UnknownCommand;
        }

        if (Status != RentalStatus.UnlockPending)
        {
            return RentalErrors.InvalidTransition;
        }

        command.MarkAcked(now);
        Status = RentalStatus.Active;
        StartedAt = now;
        Raise(new TripStartedDomainEvent(Id, VehicleId, UserId, now, startLocation, now));
        Record(RentalEventTypes.UnlockConfirmed, new { commandId, startLocation }, now);
        return Result.Success();
    }

    /// <summary>
    /// The scooter did not unlock: no ack before the deadline (<see cref="RentalUnlockFailureReasons.Timeout"/>) or it
    /// refused (<see cref="RentalUnlockFailureReasons.Rejected"/>). Fleet frees the vehicle, Billing releases the hold.
    /// </summary>
    public Result FailUnlock(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != RentalStatus.UnlockPending)
        {
            return RentalErrors.InvalidTransition;
        }

        foreach (var command in _commands.Where(c => c.IsUnlock))
        {
            if (reason == RentalUnlockFailureReasons.Rejected)
            {
                command.MarkRejected(now);
            }
            else
            {
                command.MarkExpired();
            }
        }

        Status = RentalStatus.UnlockFailed;
        FailureReason = Truncate(reason);
        EndedAt = now;
        Raise(new RentalUnlockFailedDomainEvent(Id, VehicleId, reason, now));
        Record(RentalEventTypes.UnlockFailed, new { reason }, now);
        return Result.Success();
    }

    /// <summary>
    /// The unlock ack came after the rental had already failed (§9.2.6): the scooter is open and nobody owns it.
    /// Send a <c>lock</c> command once; a second late copy changes nothing. Nothing is charged.
    /// </summary>
    public Result CompensateLateUnlock(Guid commandId, DateTimeOffset now, TimeSpan lockTimeout)
    {
        var command = _commands.Find(c => c.CommandId == commandId && c.IsUnlock);
        if (command is null)
        {
            return RentalErrors.UnknownCommand;
        }

        if (Status != RentalStatus.UnlockFailed)
        {
            return RentalErrors.InvalidTransition;
        }

        command.MarkAcked(now);
        if (CompensatedAt is not null)
        {
            return Result.Success();
        }

        CompensatedAt = now;

        var expiresAt = now + lockTimeout;
        var lockCommand = new RentalCommand(Guid.CreateVersion7(), DeviceCommandTypes.Lock, now);
        _commands.Add(lockCommand);
        Raise(new LockRequestedDomainEvent(Id, VehicleId, lockCommand.CommandId, expiresAt, now));
        Record(RentalEventTypes.LateUnlockCompensated, new { unlockCommandId = commandId, lockCommandId = lockCommand.CommandId }, now);
        return Result.Success();
    }

    /// <summary>The answer to a command this rental sent after the fact (e.g. the compensating lock): recorded only.</summary>
    public Result RecordCommandAnswer(Guid commandId, bool ok, DateTimeOffset now)
    {
        var command = _commands.Find(c => c.CommandId == commandId);
        if (command is null)
        {
            return RentalErrors.UnknownCommand;
        }

        if (ok)
        {
            command.MarkAcked(now);
        }
        else
        {
            command.MarkRejected(now);
        }

        return Result.Success();
    }

    private void Record(string type, object payload, DateTimeOffset now) =>
        _events.Add(new RentalEvent(type, JsonSerializer.Serialize(payload, PayloadJson), now));

    private static string Truncate(string reason) =>
        reason.Length <= MaxFailureReasonLength ? reason : reason[..MaxFailureReasonLength];
}
