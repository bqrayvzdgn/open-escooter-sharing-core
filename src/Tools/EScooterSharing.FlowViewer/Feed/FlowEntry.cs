using System.Text.Json;

namespace EScooterSharing.FlowViewer.Feed;

/// <summary>One thing that happened between the parts of the system.</summary>
/// <param name="Id">Order of arrival at this tool, not of occurrence: two brokers feed it.</param>
/// <param name="Source"><c>event</c> (RabbitMQ) or <c>device</c> (MQTT).</param>
/// <param name="Name">Event name (<c>TripStarted</c>) or topic suffix (<c>commands/ack</c>).</param>
internal sealed record FlowEntry(long Id, DateTimeOffset At, string Source, string Name, Guid? VehicleId, JsonElement Data);
