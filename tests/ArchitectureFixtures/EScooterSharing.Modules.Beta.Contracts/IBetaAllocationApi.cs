using System.Data.Common;

namespace EScooterSharing.Modules.Beta.Contracts;

/// <summary>A contract that writes in the caller's transaction; only Fleet's contracts may really do this (ADR-006).</summary>
public interface IBetaAllocationApi
{
    Task AllocateAsync(Guid id, DbTransaction transaction, CancellationToken cancellationToken);
}
