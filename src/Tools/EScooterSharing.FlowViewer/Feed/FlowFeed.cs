using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace EScooterSharing.FlowViewer.Feed;

/// <summary>
/// Everything the two brokers delivered, fanned out to the open pages. In memory only: restarting the tool forgets it.
/// </summary>
internal sealed class FlowFeed(IOptions<FlowViewerOptions> options, TimeProvider timeProvider)
{
    private const string TelemetryName = "telemetry";

    private readonly Lock _gate = new();
    private readonly Queue<FlowEntry> _history = new();
    // Position reports are far more frequent than anything else and only the latest matters to a late page, so they
    // are kept per scooter instead of pushing the interesting entries out of the history.
    private readonly Dictionary<Guid, FlowEntry> _latestTelemetry = [];
    private readonly List<Channel<FlowEntry>> _subscribers = [];
    private long _lastId;

    public void Add(string source, string name, Guid? vehicleId, JsonElement data)
    {
        lock (_gate)
        {
            var entry = new FlowEntry(++_lastId, timeProvider.GetUtcNow(), source, name, vehicleId, data);
            if (name == TelemetryName && vehicleId is { } id)
            {
                _latestTelemetry[id] = entry;
            }
            else
            {
                _history.Enqueue(entry);
                if (_history.Count > options.Value.HistorySize)
                {
                    _history.Dequeue();
                }
            }

            foreach (var subscriber in _subscribers)
            {
                subscriber.Writer.TryWrite(entry);
            }
        }
    }

    /// <summary>What happened so far (newer than <paramref name="afterId"/>), then everything as it arrives.</summary>
    public async IAsyncEnumerable<FlowEntry> ReadAsync(long afterId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // A page that stops reading loses its oldest entries rather than growing this process without limit.
        var channel = Channel.CreateBounded<FlowEntry>(
            new BoundedChannelOptions(options.Value.HistorySize) { FullMode = BoundedChannelFullMode.DropOldest });
        List<FlowEntry> past;
        lock (_gate)
        {
            // An id from before a restart of this tool is higher than anything we have: start over.
            var after = afterId > _lastId ? 0 : afterId;
            past = [.. _history.Concat(_latestTelemetry.Values).Where(e => e.Id > after).OrderBy(e => e.Id)];
            _subscribers.Add(channel);
        }

        try
        {
            foreach (var entry in past)
            {
                yield return entry;
            }

            await foreach (var entry in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return entry;
            }
        }
        finally
        {
            lock (_gate)
            {
                _subscribers.Remove(channel);
            }
        }
    }
}
