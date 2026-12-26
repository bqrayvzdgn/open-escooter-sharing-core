using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using EScooterSharing.Telemetry.Infrastructure;

namespace EScooterSharing.Telemetry.IntegrationTests;

[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class PartitionMaintenanceTests(TelemetryServiceFixture fixture)
{
    /// <summary>A host can be asked to stop by two callers, the second one after it has disposed its services.</summary>
    [Fact]
    public async Task StopAsync_AfterTheServiceWasDisposed_DoesNotThrow()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = new TelemetryPartitionMaintenance(
            fixture.Services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger<TelemetryPartitionMaintenance>.Instance);
        await service.StartAsync(ct);
        await service.StopAsync(ct);
        service.Dispose();

        await Should.NotThrowAsync(() => service.StopAsync(ct));
    }
}
