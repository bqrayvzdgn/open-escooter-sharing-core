using System.Net.Http.Json;
using EScooterSharing.Telemetry.Contracts.Devices;

namespace EScooterSharing.Simulator.Simulation;

/// <summary>Reads Telemetry's <c>GET /devices</c> (K23).</summary>
internal sealed class TelemetryDevicesClient(HttpClient http)
{
    public async Task<IReadOnlyList<ProvisionedDevice>> GetDevicesAsync(CancellationToken cancellationToken)
    {
        var response = await http.GetFromJsonAsync<ProvisionedDevicesResponse>("devices", cancellationToken);
        return response?.Devices ?? [];
    }
}
