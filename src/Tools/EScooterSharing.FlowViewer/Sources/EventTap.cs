using System.Text.Json;
using MassTransit;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.FlowViewer.Feed;

namespace EScooterSharing.FlowViewer.Sources;

/// <summary>
/// Copies one integration event type into the feed. The tool has its own queue, so it gets a copy of each event and
/// takes nothing away from the modules. A repeated delivery only shows up twice on the page, hence no Inbox.
/// </summary>
internal sealed class EventTap<TEvent>(FlowFeed feed) : IConsumer<TEvent>
    where TEvent : class, IIntegrationEvent
{
    public Task Consume(ConsumeContext<TEvent> context)
    {
        // The envelope as published, so the page shows the real field names and nothing is lost in a round trip.
        using var envelope = JsonDocument.Parse(context.ReceiveContext.Body.GetBytes());
        var message = envelope.RootElement.GetProperty("message").Clone();
        Guid? vehicleId = message.TryGetProperty("vehicleId", out var id) && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var guid)
            ? guid
            : null;
        feed.Add("event", typeof(TEvent).Name, vehicleId, message);
        return Task.CompletedTask;
    }
}
