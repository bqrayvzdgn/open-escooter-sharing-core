using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Modules.Rentals.Domain;

internal enum RentalCommandStatus
{
    /// <summary>Handed to the Outbox as <c>DeviceCommandRequested</c>.</summary>
    Sent,
    Acked,
    Rejected,
    Expired,
}

/// <summary>
/// A device command sent for the rental (<c>rental_commands</c>). Rentals keeps the <see cref="CommandId"/> to match
/// the scooter's answer to the rental (4.3).
/// </summary>
internal sealed class RentalCommand
{
    public const int MaxTypeLength = 30;

    private RentalCommand()
    {
        Type = string.Empty;
    }

    public RentalCommand(Guid commandId, string type, DateTimeOffset sentAt)
    {
        CommandId = commandId;
        Type = type;
        Status = RentalCommandStatus.Sent;
        SentAt = sentAt;
    }

    public Guid CommandId { get; private set; }

    /// <summary>One of <c>DeviceCommandTypes</c> (<c>unlock</c>, <c>lock</c>).</summary>
    public string Type { get; private set; }

    public RentalCommandStatus Status { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    public DateTimeOffset? AckedAt { get; private set; }

    public bool IsUnlock => Type == DeviceCommandTypes.Unlock;

    public bool IsLock => Type == DeviceCommandTypes.Lock;

    /// <summary>The scooter carried it out. Also set late (after the rental failed): the answer is still a fact.</summary>
    public void MarkAcked(DateTimeOffset at)
    {
        Status = RentalCommandStatus.Acked;
        AckedAt = at;
    }

    public void MarkRejected(DateTimeOffset at)
    {
        Status = RentalCommandStatus.Rejected;
        AckedAt = at;
    }

    public void MarkExpired()
    {
        if (Status == RentalCommandStatus.Sent)
        {
            Status = RentalCommandStatus.Expired;
        }
    }
}
