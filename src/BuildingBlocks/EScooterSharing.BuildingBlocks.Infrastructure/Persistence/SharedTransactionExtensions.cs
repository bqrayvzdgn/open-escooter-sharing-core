using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EScooterSharing.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Lets one module's write take part in another module's transaction (ADR-006). This is the exception to "modules
/// change each other only through events": only Fleet's allocation commands may use it, so that a vehicle's
/// allocation and the rental (or task) that holds it are written together or not at all.
/// </summary>
/// <remarks>
/// A PostgreSQL transaction belongs to one connection, so joining means using the caller's connection. The caller
/// passes its transaction explicitly; there is no ambient state and no <c>TransactionScope</c>, which would turn two
/// connections into a distributed transaction.
/// <para>
/// The connection is configured the caller's way. Type plugins the joining module registered for its own connections
/// (PostGIS) are not there, so what it runs on a borrowed connection must not read or write those types.
/// </para>
/// </remarks>
public static class SharedTransactionExtensions
{
    /// <summary>
    /// Moves <paramref name="context"/> onto the connection of <paramref name="transaction"/>: everything it saves
    /// from now on, Outbox rows included, commits or rolls back with that transaction. The caller owns the
    /// transaction; this context must neither commit nor dispose it. Use a context that lives no longer than the
    /// caller's unit of work (the request or message scope).
    /// </summary>
    public static async Task JoinTransactionAsync(this ModuleDbContext context, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(transaction);
        var connection = transaction.Connection
            ?? throw new ArgumentException("The transaction has already ended.", nameof(transaction));

        // Asked twice in one unit of work (allocate, then release): already there. A different transaction left over
        // from an earlier one has ended, because EF does not see the caller commit; let go of it before moving on.
        if (context.Database.CurrentTransaction is { } current)
        {
            if (ReferenceEquals(current.GetDbTransaction(), transaction))
            {
                return;
            }

            await context.Database.UseTransactionAsync(null, cancellationToken);
        }

        context.Database.SetDbConnection(connection);
        await context.Database.UseTransactionAsync(transaction, cancellationToken);
    }
}
