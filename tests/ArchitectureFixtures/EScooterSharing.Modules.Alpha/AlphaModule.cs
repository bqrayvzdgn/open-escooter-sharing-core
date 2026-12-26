using System.Data.Common;
using MassTransit;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Beta;
using EScooterSharing.Modules.Beta.Contracts;

namespace EScooterSharing.Modules.Alpha;

/// <summary>A module that deliberately breaks the rules; the architecture tests must report each break.</summary>
public static class AlphaModule
{
    public static string DependsOn => BetaModule.Name; // uses Beta's implementation assembly
}

/// <summary>Violation 2: a public type besides the module registration class.</summary>
public sealed class AlphaLeakedService;

/// <summary>Violation 3: publishes directly instead of through the Outbox.</summary>
internal sealed class AlphaHandler(IPublishEndpoint publishEndpoint)
{
    public Task HandleAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        publishEndpoint.Publish(new BetaThingHappened { OccurredAt = now }, cancellationToken);
}

/// <summary>Violation 4: joins another module's transaction without being allowed to (ADR-006).</summary>
internal sealed class AlphaTransactionJoiner
{
    public static Task JoinAsync(ModuleDbContext context, DbTransaction transaction, CancellationToken cancellationToken) =>
        context.JoinTransactionAsync(transaction, cancellationToken);
}

/// <summary>Violation 5: calls a contract that writes in the caller's transaction.</summary>
internal sealed class AlphaAllocator(IBetaAllocationApi beta)
{
    public Task AllocateAsync(Guid id, DbTransaction transaction, CancellationToken cancellationToken) =>
        beta.AllocateAsync(id, transaction, cancellationToken);
}
