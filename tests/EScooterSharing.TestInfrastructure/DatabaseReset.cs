using Npgsql;
using Respawn;

namespace EScooterSharing.TestInfrastructure;

/// <summary>
/// Empties every table in the given schemas between tests (Respawn), so tests in a collection share the
/// containers but not their data. Schema and migration history tables are kept.
/// </summary>
public sealed class DatabaseReset
{
    private const int MaxAttempts = 5;

    private readonly string _connectionString;
    private readonly string[] _schemas;
    private Respawner? _respawner;

    public DatabaseReset(string connectionString, params string[] schemas)
    {
        _connectionString = connectionString;
        _schemas = schemas;
    }

    public async Task ResetAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = _schemas,
            TablesToIgnore = ["__ef_migrations_history"],
        });

        // The host under test keeps working between tests (the Outbox processor, consumers, the capture job), so the
        // deletes can deadlock with it. PostgreSQL then aborts one side; if it was ours, deleting again is safe.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _respawner.ResetAsync(connection);
                return;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DeadlockDetected && attempt < MaxAttempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken);
            }
        }
    }
}
