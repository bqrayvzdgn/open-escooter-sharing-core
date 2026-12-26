extern alias simulator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MQTTnet;
using MQTTnet.Protocol;
using EScooterSharing.Telemetry.Commands;
using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.Telemetry.Contracts.Devices;
using EScooterSharing.Telemetry.Contracts.Mqtt;
using EScooterSharing.Telemetry.Contracts.Mqtt.Payloads;
using EScooterSharing.Telemetry.Infrastructure;
using EScooterSharing.TestInfrastructure;
using simulator::EScooterSharing.Simulator.Devices;
using FleetVehicleRegistered = EScooterSharing.Modules.Fleet.Contracts.VehicleRegistered;

namespace EScooterSharing.Telemetry.IntegrationTests;

/// <summary>
/// Step 2.7 "done" criterion: a <see cref="DeviceCommandRequested"/> from RabbitMQ reaches the scooter over MQTT, the
/// answer comes back as exactly one <see cref="DeviceCommandAcknowledged"/>, a lost answer is covered by resends, and
/// silence ends in <see cref="DeviceCommandExpired"/> (ARCHITECTURE.md §9.2). Real Mosquitto, PostgreSQL, RabbitMQ;
/// the scooter is the simulator's own <see cref="ScooterDevice"/>.
/// </summary>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class DeviceCommandGatewayTests(TelemetryServiceFixture fixture) : IAsyncLifetime
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private readonly Guid _vehicleId = Guid.CreateVersion7();
    private ScooterDevice? _device;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await ProvisionAsync(_vehicleId);
        _device = new ScooterDevice(
            new DeviceState { VehicleId = _vehicleId, Epoch = 1, Lat = 40.99, Lon = 29.03, BatteryPct = 80 },
            DeviceCredentials.DerivePassword(TelemetryServiceFixture.ProvisioningSecret, _vehicleId),
            new ScooterDeviceOptions
            {
                MqttHost = fixture.MqttHost,
                MqttPort = fixture.MqttPort,
                ParkedInterval = TimeSpan.FromMinutes(10),
                ReconnectDelay = TimeSpan.FromMilliseconds(200),
            },
            TimeProvider.System,
            NullLogger<ScooterDevice>.Instance);
        _device.Start();
        await Eventually.UntilAsync(_ => Task.FromResult(_device.IsConnected), connected => connected, Ct, because: "the scooter should connect");
    }

    public async ValueTask DisposeAsync()
    {
        if (_device is not null)
        {
            await _device.DisposeAsync();
        }
    }

    [Fact]
    public async Task Unlock_WhenScooterAnswers_UnlocksItAndPublishesOneAcknowledged()
    {
        // Arrange
        var request = Request(DeviceCommandTypes.Unlock);

        // Act
        await fixture.FleetBus.PublishAsync(request, Ct);

        // Assert
        var acknowledged = await WaitForAcknowledgedAsync(request.CommandId);
        acknowledged.Result.ShouldBe(DeviceCommandResults.Ok);
        acknowledged.VehicleId.ShouldBe(_vehicleId);
        acknowledged.CorrelationId.ShouldBe(request.CorrelationId);
        acknowledged.AfterExpiry.ShouldBeFalse();
        _device!.State.Locked.ShouldBeFalse();
        _device.CommandsExecuted.ShouldBe(1);
        (await LoadAsync(request.CommandId)).Status.ShouldBe(DeviceCommandStatus.Acknowledged);
    }

    [Fact]
    public async Task Unlock_WhenFirstAnswerIsLost_ResendsAndScooterRunsItOnce()
    {
        // Arrange: the scooter unlocks but its ack never arrives (§9.2: "cihaz açtı ama ack kayboldu")
        _device!.DropNextAcks(1);
        var request = Request(DeviceCommandTypes.Unlock);

        // Act
        await fixture.FleetBus.PublishAsync(request, Ct);

        // Assert: the resend got the repeated answer; the command ran once and was reported once
        await WaitForAcknowledgedAsync(request.CommandId);
        (await LoadAsync(request.CommandId)).Attempts.ShouldBeGreaterThanOrEqualTo(2);
        _device.CommandsExecuted.ShouldBe(1);
        fixture.FleetBus.Acknowledged.Count(a => a.CommandId == request.CommandId).ShouldBe(1);
    }

    [Fact]
    public async Task Unlock_WhenScooterNeverAnswers_ResendsThreeTimesThenPublishesExpired()
    {
        // Arrange
        _device!.DropNextAcks(int.MaxValue);
        var request = Request(DeviceCommandTypes.Unlock, expiresIn: TimeSpan.FromSeconds(2));

        // Act
        await fixture.FleetBus.PublishAsync(request, Ct);

        // Assert: first publish + 3 resends (300 ms apart in tests), then the deadline
        var expired = await Eventually.UntilAsync(
            _ => Task.FromResult(fixture.FleetBus.Expired.FirstOrDefault(e => e.CommandId == request.CommandId)),
            e => e is not null,
            Ct,
            because: "an unanswered command should expire");
        expired!.Attempts.ShouldBe(4);
        expired.CorrelationId.ShouldBe(request.CorrelationId);
        fixture.FleetBus.Acknowledged.ShouldNotContain(a => a.CommandId == request.CommandId);
    }

    [Fact]
    public async Task Ack_WhenSentByAnotherScooter_IsRejected()
    {
        // Arrange: a command for vehicle A (no simulator behind it) and a second, real scooter B
        var vehicleA = Guid.CreateVersion7();
        var vehicleB = Guid.CreateVersion7();
        await ProvisionAsync(vehicleA);
        await ProvisionAsync(vehicleB);
        using var scooterA = await TestMqttClients.ConnectDeviceAsync(fixture, vehicleA, Ct);
        using var scooterB = await TestMqttClients.ConnectDeviceAsync(fixture, vehicleB, Ct);
        var request = Request(DeviceCommandTypes.Unlock) with { VehicleId = vehicleA };
        await fixture.FleetBus.PublishAsync(request, Ct);
        await Eventually.UntilAsync(_ => TryLoadAsync(request.CommandId), c => c is { Attempts: > 0 }, Ct, because: "the command should be sent");

        // Act: B answers A's command from its own topic (the ACL allows that topic), then A answers
        var fakeTs = TimeProvider.System.GetUtcNow().AddMinutes(-5);
        await PublishAckAsync(scooterB, vehicleB, request.CommandId, fakeTs);
        var realTs = TimeProvider.System.GetUtcNow();
        await PublishAckAsync(scooterA, vehicleA, request.CommandId, realTs);

        // Assert: only A's answer counted
        var acknowledged = await WaitForAcknowledgedAsync(request.CommandId);
        acknowledged.VehicleId.ShouldBe(vehicleA);
        acknowledged.DeviceTs.ShouldBe(realTs, tolerance: TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Request_WhenSameCommandArrivesTwice_IsDeliveredOnce()
    {
        // Arrange: the same event redelivered, and the sender retrying with a new event for the same command
        var request = Request(DeviceCommandTypes.Beep);
        var retry = request with { EventId = Guid.CreateVersion7() };

        // Act
        await fixture.FleetBus.PublishAsync(request, Ct);
        await fixture.FleetBus.PublishAsync(request, Ct);
        await fixture.FleetBus.PublishAsync(retry, Ct);

        // Assert
        await WaitForAcknowledgedAsync(request.CommandId);
        (await LoadAsync(request.CommandId)).Attempts.ShouldBe(1);
        _device!.CommandsExecuted.ShouldBe(1);
        (await QueryAsync(db => db.DeviceCommands.CountAsync(c => c.VehicleId == _vehicleId, Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Lock_WhenScooterIsMoving_IsSentAgainUntilItStandsAndAnsweredOnce()
    {
        // Arrange: a scooter in the middle of a ride
        var unlock = Request(DeviceCommandTypes.Unlock);
        await fixture.FleetBus.PublishAsync(unlock, Ct);
        await WaitForAcknowledgedAsync(unlock.CommandId);
        await Eventually.UntilAsync(_ => Task.FromResult(_device!.State.IsMoving), moving => moving, Ct, because: "an unlocked scooter rides");
        var request = Request(DeviceCommandTypes.Lock, expiresIn: TimeSpan.FromSeconds(30));

        // Act
        await fixture.FleetBus.PublishAsync(request, Ct);

        // Assert: the refusal was not passed on; the retry locked the stopped scooter
        var acknowledged = await WaitForAcknowledgedAsync(request.CommandId);
        acknowledged.Result.ShouldBe(DeviceCommandResults.Ok);
        _device!.State.Locked.ShouldBeTrue();
        fixture.FleetBus.Acknowledged.Count(a => a.CommandId == request.CommandId).ShouldBe(1);
    }

    [Fact]
    public async Task Unlock_WhenALockIsStillWaiting_WithdrawsIt()
    {
        // Arrange: the lock of an earlier ride that the scooter has not answered
        _device!.DropNextAcks(int.MaxValue);
        var oldLock = Request(DeviceCommandTypes.Lock, expiresIn: TimeSpan.FromMinutes(5));
        await fixture.FleetBus.PublishAsync(oldLock, Ct);
        await Eventually.UntilAsync(_ => TryLoadAsync(oldLock.CommandId), c => c is { Attempts: > 0 }, Ct, because: "the lock should be sent");

        // Act
        await fixture.FleetBus.PublishAsync(Request(DeviceCommandTypes.Unlock), Ct);

        // Assert
        await Eventually.UntilAsync(_ => TryLoadAsync(oldLock.CommandId), c => c is { Status: DeviceCommandStatus.Expired }, Ct, because: "the stale lock should be withdrawn");
    }

    private DeviceCommandRequested Request(string type, TimeSpan? expiresIn = null) => new()
    {
        CommandId = Guid.CreateVersion7(),
        VehicleId = _vehicleId,
        Type = type,
        ExpiresAt = TimeProvider.System.GetUtcNow() + (expiresIn ?? Deadline),
        CorrelationId = Guid.CreateVersion7(),
        OccurredAt = TimeProvider.System.GetUtcNow(),
    };

    private async Task ProvisionAsync(Guid vehicleId)
    {
        await fixture.FleetBus.PublishAsync(
            new FleetVehicleRegistered { VehicleId = vehicleId, VehicleTypeId = Guid.CreateVersion7(), OccurredAt = TimeProvider.System.GetUtcNow() },
            Ct);
        await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Devices.AsNoTracking().AnyAsync(d => d.Id == vehicleId, Ct)),
            exists => exists,
            Ct,
            because: "Telemetry should provision the scooter");
    }

    private static async Task PublishAckAsync(IMqttClient client, Guid vehicleId, Guid commandId, DateTimeOffset ts)
    {
        var ack = new CommandAckPayload { V = MqttPayloads.CurrentVersion, Epoch = 1, Seq = 1, CommandId = commandId, Result = DeviceCommandResults.Ok, Ts = ts };
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(MqttTopics.CommandAckFor(vehicleId))
            .WithPayload(MqttPayloads.Serialize(ack))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        (await client.PublishAsync(message, Ct)).ReasonCode.ShouldBe(MqttClientPublishReasonCode.Success);
    }

    private async Task<DeviceCommandAcknowledged> WaitForAcknowledgedAsync(Guid commandId) =>
        (await Eventually.UntilAsync(
            _ => Task.FromResult(fixture.FleetBus.Acknowledged.FirstOrDefault(a => a.CommandId == commandId)),
            a => a is not null,
            Ct,
            because: "the scooter's answer should reach RabbitMQ"))!;

    private async Task<DeviceCommand> LoadAsync(Guid commandId) => (await TryLoadAsync(commandId))!;

    private Task<DeviceCommand?> TryLoadAsync(Guid commandId) =>
        QueryAsync(db => db.DeviceCommands.AsNoTracking().SingleOrDefaultAsync(c => c.Id == commandId, Ct));

    private async Task<T> QueryAsync<T>(Func<TelemetryDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TelemetryDbContext>());
    }
}
