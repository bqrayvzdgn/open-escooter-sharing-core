using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace EScooterSharing.Modules.Rentals;

internal static class RentalsTelemetry
{
    public static readonly ActivitySource ActivitySource = new(RentalsModule.TelemetryName);

    private static readonly Meter Meter = new(RentalsModule.TelemetryName);

    /// <summary>
    /// <c>POST /rentals</c> answers, tagged with <c>outcome</c> (<c>accepted</c>, <c>replayed</c> or the error code).
    /// A rise in <c>rentals.vehicle_already_rented</c> means riders are racing for the same scooters.
    /// </summary>
    public static readonly Counter<long> Requests = Meter.CreateCounter<long>(
        "rentals.requests", unit: "{request}", description: "Rental requests by outcome.");

    /// <summary>Rentals failed by the sweeper because no unlock ack came before the deadline (§9.2.4).</summary>
    public static readonly Counter<long> UnlockTimeouts = Meter.CreateCounter<long>(
        "rentals.unlock_timeouts", unit: "{rental}", description: "Rentals failed for lack of an unlock ack.");

    /// <summary>
    /// Time from sending the unlock command to the scooter's ack. Its tail tells whether <c>Rentals:UnlockTimeout</c>
    /// is long enough.
    /// </summary>
    public static readonly Histogram<double> UnlockAckLatency = Meter.CreateHistogram<double>(
        "rentals.unlock_ack_latency", unit: "ms", description: "Unlock command to ack.");

    /// <summary>Late unlock acks answered with a compensating lock (§9.2.6).</summary>
    public static readonly Counter<long> LateUnlockCompensations = Meter.CreateCounter<long>(
        "rentals.late_unlock_compensations", unit: "{rental}", description: "Compensating locks after a late unlock ack.");
}
