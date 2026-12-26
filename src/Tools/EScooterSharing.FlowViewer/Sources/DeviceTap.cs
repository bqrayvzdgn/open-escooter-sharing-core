using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Formatter;
using EScooterSharing.FlowViewer.Feed;
using EScooterSharing.Telemetry.Contracts.Mqtt;

namespace EScooterSharing.FlowViewer.Sources;

/// <summary>
/// Listens to all traffic between the scooters and the cloud on the MQTT broker.
/// </summary>
/// <remarks>
/// The broker denies everything that a role does not allow, and the Telemetry service's role only allows a shared
/// subscription (joining that group would steal its messages). So at start this tool uses the Dynamic Security admin,
/// which is itself administered over MQTT (commands published to <c>$CONTROL/...</c>), to give itself a user that may
/// only read <c>v1/scooters/#</c>.
/// </remarks>
internal sealed partial class DeviceTap(FlowFeed feed, IOptions<FlowViewerOptions> options, ILogger<DeviceTap> logger) : BackgroundService
{
    private const string Observer = "flow-viewer";
    private const string ControlTopic = "$CONTROL/dynamic-security/v1";
    private const string AllScooters = MqttTopics.Root + "/#";
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ObserveAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                LogBrokerUnavailable(logger, ex, options.Value.ReconnectDelay);
            }

            await Task.Delay(options.Value.ReconnectDelay, stoppingToken);
        }
    }

    /// <summary>Returns when the connection is lost.</summary>
    private async Task ObserveAsync(CancellationToken cancellationToken)
    {
        var password = Guid.NewGuid().ToString("N");
        await ProvisionObserverAsync(password, cancellationToken);

        using var client = new MqttClientFactory().CreateMqttClient();
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.DisconnectedAsync += _ =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };
        client.ApplicationMessageReceivedAsync += args =>
        {
            Record(args.ApplicationMessage.Topic, args.ApplicationMessage.Payload);
            return Task.CompletedTask;
        };
        await client.ConnectAsync(ClientOptions(Observer, Observer, password), cancellationToken);
        await client.SubscribeAsync(
            new MqttClientSubscribeOptionsBuilder().WithTopicFilter(f => f.WithTopic(AllScooters).WithAtLeastOnceQoS()).Build(),
            cancellationToken);
        LogObserving(logger, AllScooters);

        await disconnected.Task.WaitAsync(cancellationToken);
    }

    /// <summary><c>v1/scooters/{vehicleId}/{name}</c> becomes a feed entry.</summary>
    private void Record(string topic, ReadOnlySequence<byte> payload)
    {
        var parts = topic.Split('/', 4);
        if (parts.Length != 4 || !Guid.TryParse(parts[2], out var vehicleId))
        {
            return;
        }

        JsonElement data;
        try
        {
            using var document = JsonDocument.Parse(payload);
            data = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            data = JsonSerializer.SerializeToElement(new { unreadable = true, bytes = payload.Length });
        }

        feed.Add("device", parts[3], vehicleId, data);
    }

    private async Task ProvisionObserverAsync(string password, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var admin = new MqttClientFactory().CreateMqttClient();
        TaskCompletionSource<string>? answer = null;
        admin.ApplicationMessageReceivedAsync += args =>
        {
            answer?.TrySetResult(args.ApplicationMessage.ConvertPayloadToString());
            return Task.CompletedTask;
        };
        await admin.ConnectAsync(
            ClientOptions($"{Observer}-admin-{Guid.CreateVersion7():N}", settings.MqttAdminUsername, settings.MqttAdminPassword),
            cancellationToken);
        await admin.SubscribeAsync(
            new MqttClientSubscribeOptionsBuilder().WithTopicFilter(f => f.WithTopic(ControlTopic + "/response").WithAtLeastOnceQoS()).Build(),
            cancellationToken);

        // Returns the broker's error text, or null on success.
        async Task<string?> RunAsync(JsonObject command)
        {
            var correlationId = Guid.NewGuid().ToString("N");
            command["correlationData"] = correlationId;
            answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            await admin.PublishStringAsync(
                ControlTopic, new JsonObject { ["commands"] = new JsonArray(command) }.ToJsonString(), cancellationToken: cancellationToken);

            while (true)
            {
                using var response = JsonDocument.Parse(await answer.Task.WaitAsync(CommandTimeout, cancellationToken));
                var first = response.RootElement.GetProperty("responses")[0];
                // Other admins (the Telemetry service) get their answers on the same topic.
                if (first.TryGetProperty("correlationData", out var echoed) && echoed.GetString() == correlationId)
                {
                    return first.TryGetProperty("error", out var error) ? error.GetString() : null;
                }

                answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        // "Create, or overwrite if it is already there", so a restart of the tool ends in the same state.
        async Task EnsureAsync(string kind, Func<string, JsonObject> command)
        {
            var error = await RunAsync(command("create" + kind));
            if (error == kind + " already exists")
            {
                error = await RunAsync(command("modify" + kind));
            }

            if (error is not null)
            {
                throw new InvalidOperationException($"The broker refused to set up the observer {kind}: {error}");
            }
        }

        await EnsureAsync("Role", name => new JsonObject
        {
            ["command"] = name,
            ["rolename"] = Observer,
            ["textdescription"] = "Development tool: reads all device traffic, sends nothing.",
            ["allowwildcardsubs"] = true,
            ["acls"] = new JsonArray(Acl("subscribePattern", AllScooters), Acl("publishClientReceive", AllScooters)),
        });
        await EnsureAsync("Client", name => new JsonObject
        {
            ["command"] = name,
            ["username"] = Observer,
            ["password"] = password,
            ["roles"] = new JsonArray(new JsonObject { ["rolename"] = Observer }),
        });
    }

    private static JsonObject Acl(string type, string topic) => new() { ["acltype"] = type, ["topic"] = topic, ["allow"] = true };

    private MqttClientOptions ClientOptions(string clientId, string username, string password) =>
        new MqttClientOptionsBuilder()
            .WithTcpServer(options.Value.MqttHost, options.Value.MqttPort)
            .WithClientId(clientId)
            .WithCredentials(username, password)
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .Build();

    [LoggerMessage(Level = LogLevel.Information, Message = "Listening to {TopicFilter}")]
    private static partial void LogObserving(ILogger logger, string topicFilter);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No connection to the MQTT broker; retrying in {Delay}")]
    private static partial void LogBrokerUnavailable(ILogger logger, Exception exception, TimeSpan delay);
}
