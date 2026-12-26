using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EScooterSharing.Modules.Billing.Infrastructure;

/// <summary>Runs <see cref="CaptureJob"/> every <see cref="CaptureOptions.Interval"/>.</summary>
internal sealed partial class CaptureService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<CaptureOptions> options,
    ILogger<CaptureService> logger) : BackgroundService
{
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transient failure (database down) must not stop the loop; it is logged and retried.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<CaptureJob>().RunOnceAsync(timeProvider.GetUtcNow(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogFailed(logger, ex);
            }

            try
            {
                await Task.Delay(options.Value.Interval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Capture pass failed; retrying after the interval")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
