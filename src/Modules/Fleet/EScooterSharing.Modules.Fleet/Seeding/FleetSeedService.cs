using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EScooterSharing.Modules.Fleet.Seeding;

/// <summary>
/// <see cref="FleetSeedOptions.Enabled"/> açıkken, host başlarken <see cref="FleetSeeder"/>'ı bir kez çalıştırır.
/// Migration'lardan sonra kaydedilir, yani tablolar hazırdır.
/// </summary>
internal sealed class FleetSeedService(IServiceScopeFactory scopeFactory, IOptions<FleetSeedOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FleetSeeder>().SeedAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
