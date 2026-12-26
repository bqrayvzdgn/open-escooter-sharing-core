using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using EScooterSharing.FlowViewer;
using EScooterSharing.FlowViewer.Feed;
using EScooterSharing.FlowViewer.Sources;

// The flow viewer: drive one ride from a web page and watch the HTTP calls, integration events and MQTT messages it
// causes. A development tool only.
var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsProduction())
{
    throw new InvalidOperationException("The flow viewer is a development tool: it holds broker admin credentials and shows every rider's events.");
}

builder.Services.AddOptions<FlowViewerOptions>()
    .BindConfiguration(FlowViewerOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
var rabbitMq = builder.Configuration.GetConnectionString("RabbitMq")
    ?? throw new InvalidOperationException("Connection string 'RabbitMq' is missing.");

builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<FlowFeed>();
builder.Services.AddEventTaps(rabbitMq);
builder.Services.AddHostedService<DeviceTap>();
builder.Services.AddHttpClient(nameof(ApiForwarder), (services, http) =>
    http.BaseAddress = services.GetRequiredService<IOptions<FlowViewerOptions>>().Value.ApiBaseUrl);
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHealthChecks("/health");
// From the output folder: a linked file is not part of the project's wwwroot when run with "dotnet run".
app.MapGet("/zones.json", () => Results.File(Path.Combine(AppContext.BaseDirectory, "zones.json"), "application/json"));

app.MapMethods("/api/{**path}", ["GET", "POST"], ApiForwarder.ForwardAsync);

// Server-Sent Events: one long HTTP response the browser reads with EventSource; it reconnects by itself and sends
// the last id it saw.
app.MapGet("/feed", (HttpContext context, FlowFeed feed, IHostApplicationLifetime lifetime) =>
{
    var lastSeen = long.TryParse(context.Request.Headers["Last-Event-ID"], CultureInfo.InvariantCulture, out var id) ? id : 0;
    return TypedResults.ServerSentEvents(Stream(feed, lastSeen, lifetime.ApplicationStopping, context.RequestAborted));
});

await app.RunAsync();

static async IAsyncEnumerable<SseItem<FlowEntry>> Stream(
    FlowFeed feed, long lastSeen, CancellationToken stopping, [EnumeratorCancellation] CancellationToken aborted)
{
    // An open page must not hold up shutdown.
    using var cancel = CancellationTokenSource.CreateLinkedTokenSource(stopping, aborted);
    await using var entries = feed.ReadAsync(lastSeen, cancel.Token).GetAsyncEnumerator(cancel.Token);
    while (true)
    {
        try
        {
            if (!await entries.MoveNextAsync())
            {
                yield break;
            }
        }
        catch (OperationCanceledException)
        {
            yield break;
        }

        yield return new SseItem<FlowEntry>(entries.Current) { EventId = entries.Current.Id.ToString(CultureInfo.InvariantCulture) };
    }
}

/// <summary>Entry point; public so tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
