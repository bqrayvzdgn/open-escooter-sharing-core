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
}
