using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.Telemetry.Contracts.Mqtt.Payloads;

namespace EScooterSharing.Simulator.Devices;

/// <summary>
/// The firmware's command rules (ARCHITECTURE.md §9.2.2): a command ID runs at most once, a copy gets the earlier
/// answer again, and a command past its deadline is refused instead of run.
/// </summary>
internal static class CommandProcessor
{
    /// <summary>
    /// Handles <paramref name="command"/> against <paramref name="state"/> and returns the answer.
    /// <paramref name="executed"/> is false for a repeat (nothing changed on the scooter).
    /// </summary>
    public static ProcessedCommand Process(CommandPayload command, DeviceState state, DateTimeOffset receivedAt, int remember, out bool executed)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(state);

        var earlier = state.ProcessedCommands.Find(c => c.CommandId == command.CommandId);
        if (earlier is not null)
        {
            executed = false;
            return earlier;
        }

        // Both deadlines must allow it: expiresAt (the cloud's clock) and ttlSeconds counted from receipt (ours),
        // because this scooter's clock might be off (§9.2 note). Receipt is now, so the TTL only rules out a zero TTL.
        var expired = receivedAt >= command.ExpiresAt || command.TtlSeconds <= 0;
        if (!expired && command.Type == DeviceCommandTypes.Lock && !state.Locked && state.IsMoving)
        {
            // FR-DV-07: never lock a rolling scooter. Not remembered, so the same command works once it stands.
            state.Stopping = true;
            executed = false;
            return Rejected(command.CommandId, DeviceCommandRejections.Moving);
        }

        var outcome = expired
            ? Rejected(command.CommandId, DeviceCommandRejections.Expired)
            : Execute(command, state);
        executed = outcome.Result == DeviceCommandResults.Ok;

        state.ProcessedCommands.Add(outcome);
        if (state.ProcessedCommands.Count > remember)
        {
            state.ProcessedCommands.RemoveRange(0, state.ProcessedCommands.Count - remember);
        }

        return outcome;
    }

    private static ProcessedCommand Execute(CommandPayload command, DeviceState state)
    {
        switch (command.Type)
        {
            case DeviceCommandTypes.Unlock:
                state.Locked = false;
                state.Stopping = false;
                return Ok(command.CommandId);
            case DeviceCommandTypes.Lock:
                state.Locked = true;
                state.Stopping = false;
                state.IsMoving = false;
                return Ok(command.CommandId);
            case DeviceCommandTypes.SetSpeedLimit when command.Args.MaxKph is > 0:
                state.MaxKph = command.Args.MaxKph;
                return Ok(command.CommandId);
            case DeviceCommandTypes.SetSpeedLimit:
                return Rejected(command.CommandId, DeviceCommandRejections.InvalidArguments);
            case DeviceCommandTypes.Beep:
                return Ok(command.CommandId);
            default:
                return Rejected(command.CommandId, DeviceCommandRejections.UnknownType);
        }
    }

    private static ProcessedCommand Ok(Guid commandId) => new(commandId, DeviceCommandResults.Ok, null);

    private static ProcessedCommand Rejected(Guid commandId, string reason) => new(commandId, DeviceCommandResults.Rejected, reason);
}
