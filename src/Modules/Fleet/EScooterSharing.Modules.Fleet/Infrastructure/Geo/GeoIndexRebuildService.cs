using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// Host başlarken Redis haritasını PostgreSQL'den bir kez yeniden kurar (migration ve seed'den sonra kaydedilir).
/// Redis'i kaybetmeyi güvenli yapan budur: yeniden başlatma, boş Redis ya da kaçırılan event'ler burada onarılır.
/// </summary>
/// <remarks>
/// Yeniden kurma sürerken tüketilen bir durum değişikliğinin üzerine biraz daha eski olan anlık görüntü yazılabilir;
/// o aracın bir sonraki değişikliği ya da bir sonraki yeniden başlatma bunu düzeltir. Redis yalnızca bir okuma
/// kopyası olduğu için kabul edildi (ARCHITECTURE.md §12).
/// </remarks>
internal sealed partial class GeoIndexRebuildService(IServiceScopeFactory scopeFactory, ILogger<GeoIndexRebuildService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var count = await scope.ServiceProvider.GetRequiredService<VehicleGeoProjection>().RebuildAsync(cancellationToken);
            LogRebuilt(logger, count);
        }
        catch (Exception ex) when (ex is RedisException or RedisTimeoutException)
        {
            // Redis yoksa yakın araç araması PostGIS'e düşer; uygulama yine de başlamalı.
            LogRedisUnavailable(logger, ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Fleet geo index rebuilt with {Count} available vehicles")]
    private static partial void LogRebuilt(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fleet geo index was not rebuilt: Redis is unavailable")]
    private static partial void LogRedisUnavailable(ILogger logger, Exception exception);
}
