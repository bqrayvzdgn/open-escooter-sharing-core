using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Bound from <c>Postgres</c> and validated at startup (ARCHITECTURE.md K32).</summary>
public sealed class PostgresOptions
{
    public const string SectionName = "Postgres";

    /// <summary>
    /// Upper bound of the process's single connection pool. Every process sharing a PostgreSQL server must fit
    /// its pool into the server's <c>max_connections</c> (100 by default); when the pool is full, requests wait
    /// for a free connection instead of failing with <c>53300 too many clients</c>.
    /// </summary>
    [Range(1, 500)]
    public int MaxPoolSize { get; set; }
}
