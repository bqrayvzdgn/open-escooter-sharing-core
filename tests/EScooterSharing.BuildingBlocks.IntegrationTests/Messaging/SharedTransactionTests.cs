using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.BuildingBlocks.IntegrationTests.Messaging.Modules.Ping;
using EScooterSharing.BuildingBlocks.IntegrationTests.Messaging.Modules.Pong;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.BuildingBlocks.IntegrationTests.Messaging;

/// <summary>
/// ADR-006 on real PostgreSQL: two modules, each with its own <c>DbContext</c> and schema, write in one transaction.
/// The host is never started, so no Outbox processor touches the rows while the test reads them.
/// </summary>
[Collection(InfrastructureTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class SharedTransactionTests(InfrastructureFixture infrastructure) : IAsyncLifetime
{
    private readonly IHost _host = MessagingHost.Build(infrastructure);
    private readonly DatabaseReset _reset = new(infrastructure.PostgresConnectionString, "ping", "pong");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await MessagingHost.EnsureSchemaAsync(_host.Services, Ct);
        await _reset.ResetAsync(Ct);
    }

    public ValueTask DisposeAsync()
    {
        _host.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task JoinTransaction_WhenTheEarlierTransactionHasEnded_MovesToTheNewOne()
    {
        // Arrange: one unit of work that retries, or handles a second message, with the same context
        await using var scope = _host.Services.CreateAsyncScope();
        var caller = scope.ServiceProvider.GetRequiredService<PongDbContext>();
        var participant = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        await using (var first = await caller.Database.BeginTransactionAsync(Ct))
        {
            await participant.JoinTransactionAsync(first.GetDbTransaction(), Ct);
            await first.RollbackAsync(Ct);
        }

        await using var second = await caller.Database.BeginTransactionAsync(Ct);

        // Act
        await participant.JoinTransactionAsync(second.GetDbTransaction(), Ct);
        await participant.JoinTransactionAsync(second.GetDbTransaction(), Ct);
        participant.Pings.Add(PingMessage.Create("second", DateTimeOffset.UtcNow));
        await participant.SaveChangesAsync(Ct);
        var seenBeforeCommit = await CountAsync();
        await second.CommitAsync(Ct);

        // Assert
        seenBeforeCommit.ShouldBe((0, 0, 0));
        (await CountAsync()).ShouldBe((1, 1, 0));
    }

    [Fact]
    public async Task JoinTransaction_WhenCallerCommits_BothModulesWritesAndOutboxAppearTogether()
    {
        // Arrange
        await using var scope = _host.Services.CreateAsyncScope();
        var caller = scope.ServiceProvider.GetRequiredService<PongDbContext>();
        var participant = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        await using var transaction = await caller.Database.BeginTransactionAsync(Ct);

        // Act
        await participant.JoinTransactionAsync(transaction.GetDbTransaction(), Ct);
        participant.Pings.Add(PingMessage.Create("shared", DateTimeOffset.UtcNow));
        await participant.SaveChangesAsync(Ct);
        caller.ReceivedPings.Add(new ReceivedPing(Guid.CreateVersion7(), "shared"));
        await caller.SaveChangesAsync(Ct);
        var seenBeforeCommit = await CountAsync();
        await transaction.CommitAsync(Ct);

        // Assert
        seenBeforeCommit.ShouldBe((0, 0, 0));
        (await CountAsync()).ShouldBe((1, 1, 1));
    }

    [Fact]
    public async Task JoinTransaction_WhenCallersWriteFails_ParticipantsWriteAndOutboxRollBack()
    {
        // Arrange: the caller's row already exists, so its insert will violate the primary key
        var taken = await SaveReceivedPingAsync();
        await using var scope = _host.Services.CreateAsyncScope();
        var caller = scope.ServiceProvider.GetRequiredService<PongDbContext>();
        var participant = scope.ServiceProvider.GetRequiredService<PingDbContext>();

        // Act
        await using (var transaction = await caller.Database.BeginTransactionAsync(Ct))
        {
            await participant.JoinTransactionAsync(transaction.GetDbTransaction(), Ct);
            participant.Pings.Add(PingMessage.Create("must not survive", DateTimeOffset.UtcNow));
            await participant.SaveChangesAsync(Ct);
            caller.ReceivedPings.Add(new ReceivedPing(taken, "duplicate"));
            var failure = await Should.ThrowAsync<DbUpdateException>(() => caller.SaveChangesAsync(Ct));
            PostgresErrors.IsUniqueViolation(failure).ShouldBeTrue();
        }

        // Assert
        (await CountAsync()).ShouldBe((0, 0, 1));
    }

    [Fact]
    public async Task JoinTransaction_WhenParticipantsWriteFails_CallerRollsBackAndCanStillRead()
    {
        // Arrange
        var taken = await SaveReceivedPingAsync();
        await using var scope = _host.Services.CreateAsyncScope();
        var caller = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        var participant = scope.ServiceProvider.GetRequiredService<PongDbContext>();

        // Act: the caller saved first, then the other module lost a race on its unique key
        await using (var transaction = await caller.Database.BeginTransactionAsync(Ct))
        {
            caller.Pings.Add(PingMessage.Create("must not survive", DateTimeOffset.UtcNow));
            await caller.SaveChangesAsync(Ct);
            await participant.JoinTransactionAsync(transaction.GetDbTransaction(), Ct);
            participant.ReceivedPings.Add(new ReceivedPing(taken, "duplicate"));
            await Should.ThrowAsync<DbUpdateException>(() => participant.SaveChangesAsync(Ct));
            await transaction.RollbackAsync(Ct);
        }

        // Assert: nothing of the caller's survives, and it can go on to read (the replay path of POST /rentals)
        caller.ChangeTracker.Clear();
        (await caller.Pings.CountAsync(Ct)).ShouldBe(0);
        (await CountAsync()).ShouldBe((0, 0, 1));
    }

    [Fact]
    public async Task JoinTransaction_WhenParticipantWasUsedBeforeAndAfter_KeepsWorking()
    {
        // Arrange: a scoped context that already ran a query on its own connection
        await using var scope = _host.Services.CreateAsyncScope();
        var caller = scope.ServiceProvider.GetRequiredService<PongDbContext>();
        var participant = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        (await participant.Pings.CountAsync(Ct)).ShouldBe(0);

        // Act
        await using (var transaction = await caller.Database.BeginTransactionAsync(Ct))
        {
            await participant.JoinTransactionAsync(transaction.GetDbTransaction(), Ct);
            participant.Pings.Add(PingMessage.Create("inside", DateTimeOffset.UtcNow));
            await participant.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
        }

        // Assert
        (await participant.Pings.CountAsync(Ct)).ShouldBe(1);
    }

    private async Task<Guid> SaveReceivedPingAsync()
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PongDbContext>();
        var id = Guid.CreateVersion7();
        db.ReceivedPings.Add(new ReceivedPing(id, "already there"));
        await db.SaveChangesAsync(Ct);
        return id;
    }

    /// <summary>What another connection sees: ping rows, ping Outbox rows, pong rows.</summary>
    private async Task<(int Pings, int Outbox, int Received)> CountAsync()
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var ping = scope.ServiceProvider.GetRequiredService<PingDbContext>();
        var pong = scope.ServiceProvider.GetRequiredService<PongDbContext>();
        return (
            await ping.Pings.CountAsync(Ct),
            await ping.Set<OutboxMessage>().CountAsync(Ct),
            await pong.ReceivedPings.CountAsync(Ct));
    }
}
