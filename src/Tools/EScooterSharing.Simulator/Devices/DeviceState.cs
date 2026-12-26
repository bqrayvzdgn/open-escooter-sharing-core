namespace EScooterSharing.Simulator.Devices;

/// <summary>
/// What a scooter remembers across restarts (its "flash memory"): the boot counter, where it was last parked, its
/// lock and the answers to the commands it already ran.
/// </summary>
/// <remarks>Public because integration tests drive <see cref="ScooterDevice"/> directly (ARCHITECTURE.md §16).</remarks>
public sealed class DeviceState
{
    public required Guid VehicleId { get; init; }

    /// <summary>Boot counter. <see cref="Simulation.DeviceStateStore"/> adds one at every start, as real firmware would.</summary>
    public long Epoch { get; set; }

    public double Lat { get; set; }

    public double Lon { get; set; }

    public int BatteryPct { get; set; }

    /// <summary>A scooter starts locked; <c>unlock</c> starts a trip.</summary>
    public bool Locked { get; set; } = true;

    /// <summary>True while the scooter is rolling; a moving scooter refuses to lock.</summary>
    public bool IsMoving { get; set; }

    /// <summary>The rider was told the scooter cannot lock while moving, and is pulling over.</summary>
    public bool Stopping { get; set; }

    /// <summary>Set by <c>set_speed_limit</c>; null means the scooter's own maximum.</summary>
    public int? MaxKph { get; set; }

    /// <summary>The most recent commands and their answers, oldest first, so a resent command is answered, not rerun.</summary>
    public List<ProcessedCommand> ProcessedCommands { get; init; } = [];
}

/// <summary>A command the scooter has handled and the answer it gave.</summary>
public sealed record ProcessedCommand(Guid CommandId, string Result, string? Reason);
