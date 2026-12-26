using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.BuildingBlocks.Domain;

namespace EScooterSharing.Telemetry.Commands;

/// <summary>Where a command stands in the gateway.</summary>
internal enum DeviceCommandStatus
{
    /// <summary>Stored, not published yet.</summary>
    Pending,

    /// <summary>Published at least once, waiting for the device's answer; resent on <see cref="DeviceCommand.NextAttemptAt"/>.</summary>
    Sent,

    /// <summary>The device answered (ok or rejected). Final.</summary>
    Acknowledged,

    /// <summary>No answer before <see cref="DeviceCommand.ExpiresAt"/>. A late answer can still move it to <see cref="Acknowledged"/>.</summary>
    Expired,
}

/// <summary>How the gateway resends (section <c>Telemetry:Commands</c>).</summary>
internal sealed record ResendPolicy(TimeSpan ResendInterval, int MaxResends);

/// <summary>
/// One command on its way to a scooter (ARCHITECTURE.md §9.2): published, resent with the same ID until the device
/// answers, and given up at <see cref="ExpiresAt"/>. The table row is the gateway's memory, so a restart loses nothing.
/// </summary>
internal sealed class DeviceCommand : AggregateRoot<Guid>
{
    private DeviceCommand(Guid id, Guid vehicleId, string type, int? maxKph, DateTimeOffset createdAt, DateTimeOffset expiresAt)
        : base(id)
    {
        VehicleId = vehicleId;
        Type = type;
        MaxKph = maxKph;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        NextAttemptAt = createdAt;
    }

    public Guid CommandId => Id;

    public Guid VehicleId { get; private set; }

    public string Type { get; private set; }

    public int? MaxKph { get; private set; }

    public DeviceCommandStatus Status { get; private set; } = DeviceCommandStatus.Pending;

    /// <summary>How many times the command was published.</summary>
    public int Attempts { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>When the dispatcher should next look at this command (publish, resend or expire).</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    public DateTimeOffset? LastSentAt { get; private set; }

    public DateTimeOffset? AckedAt { get; private set; }

    public string? Result { get; private set; }

    public string? Reason { get; private set; }

    public Guid? CorrelationId { get; private set; }

    /// <summary>W3C trace context of the request, sent along with every publish so the trace reaches the device.</summary>
    public string? TraceParent { get; private set; }

    public static DeviceCommand Request(
        Guid commandId, Guid vehicleId, string type, int? maxKph, DateTimeOffset expiresAt, Guid? correlationId, string? traceParent, DateTimeOffset now) =>
        new(commandId, vehicleId, type, maxKph, now, expiresAt)
        {
            CorrelationId = correlationId,
            TraceParent = traceParent,
        };

    /// <summary>Waiting for a (re)send or for its deadline.</summary>
    public bool IsOpen => Status is DeviceCommandStatus.Pending or DeviceCommandStatus.Sent;

    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>
    /// Records one publish. The next look is a resend after <see cref="ResendPolicy.ResendInterval"/> while resends
    /// are left, otherwise the deadline (never later than it either way).
    /// </summary>
    public void MarkSent(DateTimeOffset now, ResendPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (!IsOpen)
        {
            return;
        }

        Attempts++;
        Status = DeviceCommandStatus.Sent;
        LastSentAt = now;
        var resendsUsed = Attempts - 1;
        var next = resendsUsed < policy.MaxResends ? now + policy.ResendInterval : ExpiresAt;
        NextAttemptAt = next < ExpiresAt ? next : ExpiresAt;
    }

    /// <summary>Gives up on an unanswered command once its deadline passed. Returns false if there was nothing to do.</summary>
    public bool Expire(DateTimeOffset now)
    {
        if (!IsOpen || !IsExpiredAt(now))
        {
            return false;
        }

        Status = DeviceCommandStatus.Expired;
        Raise(new DeviceCommandExpiredDomainEvent(this, now));
        return true;
    }

    /// <summary>
    /// Records the device's answer. Only the first answer counts: a repeated ack (the device answers every resend)
    /// changes nothing and raises nothing. An answer after expiry is still recorded and published, because the
    /// device may really have unlocked and Rentals must compensate (§9.2.6).
    /// </summary>
    /// <summary>
    /// A moving scooter's "not now" to a <c>lock</c>: keep the command open and try again after
    /// <paramref name="retryIn"/>. These refusals do not use up resends; the command's expiry still ends them.
    /// </summary>
    /// <returns>False if this answer is anything else; record it with <see cref="Acknowledge"/>.</returns>
    public bool DeferWhileMoving(string result, string? reason, DateTimeOffset now, TimeSpan retryIn)
    {
        if (!IsOpen || Type != DeviceCommandTypes.Lock
            || result != DeviceCommandResults.Rejected || reason != DeviceCommandRejections.Moving)
        {
            return false;
        }

        Status = DeviceCommandStatus.Sent;
        Attempts = 0;
        NextAttemptAt = now + retryIn < ExpiresAt ? now + retryIn : ExpiresAt;
        return true;
    }

    /// <summary>Withdraws an open command that a newer one has made wrong. Nobody is told: its sender has moved on.</summary>
    public void Withdraw()
    {
        if (IsOpen)
        {
            Status = DeviceCommandStatus.Expired;
        }
    }

    public bool Acknowledge(string result, string? reason, DateTimeOffset deviceTs, DateTimeOffset now)
    {
        if (Status == DeviceCommandStatus.Acknowledged)
        {
            return false;
        }

        var afterExpiry = Status == DeviceCommandStatus.Expired;
        Status = DeviceCommandStatus.Acknowledged;
        AckedAt = now;
        Result = result;
        Reason = reason;
        Raise(new DeviceCommandAcknowledgedDomainEvent(this, deviceTs, afterExpiry, now));
        return true;
    }
}

internal sealed record DeviceCommandAcknowledgedDomainEvent(DeviceCommand Command, DateTimeOffset DeviceTs, bool AfterExpiry, DateTimeOffset OccurredAt) : IDomainEvent;

internal sealed record DeviceCommandExpiredDomainEvent(DeviceCommand Command, DateTimeOffset OccurredAt) : IDomainEvent;
