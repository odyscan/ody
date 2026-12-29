using Microsoft.Data.Sqlite;

namespace Odyssey.OpenCli.Store;

/// <summary>Opens connections to one workspace's SQLite database, with one connection string and pool.</summary>
/// <remarks>
/// The first open creates the workspace folder and applies the schema, once per instance: a database
/// another process deletes or resets later is not noticed.
/// </remarks>
internal sealed class SqliteWorkspaceConnection(OdysseyWorkspace workspace)
{
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30);

    private readonly OdysseyWorkspace _workspace = workspace;
    private readonly string _connectionString = BuildConnectionString(workspace);
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private volatile bool _schemaApplied;

    /// <summary>Called once, after a database in another format was emptied.</summary>
    public Action OnReset { get; init; } = static () => { };

    /// <summary>
    /// The connection string for a workspace's database, for clearing its pool or opening it directly.
    /// Stores go through <see cref="OpenAsync"/> instead.
    /// </summary>
    public static string BuildConnectionString(OdysseyWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return new SqliteConnectionStringBuilder
        {
            DataSource = workspace.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true,
            ForeignKeys = true,
        }.ToString();
    }

    /// <summary>
    /// Opens a connection the caller owns and must dispose. The first call also creates the
    /// workspace folder and applies the schema.
    /// </summary>
    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        if (!_schemaApplied)
        {
            await ApplySchemaOnceAsync(cancellationToken).ConfigureAwait(false);
        }

        return await OpenRawAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ApplySchemaOnceAsync(CancellationToken cancellationToken)
    {
        await _schemaGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_schemaApplied)
            {
                return;
            }

            using var activity = OpenCliTelemetry.Source.StartActivity("store.schema.apply");
            _workspace.EnsureCreated();

            await using var connection = await OpenRawAsync(cancellationToken).ConfigureAwait(false);
            var reset = await LocalStoreSchema.ApplyAsync(connection, cancellationToken).ConfigureAwait(false);
            activity?.SetTag("reset", reset);

            _schemaApplied = true;
            if (reset)
            {
                OnReset();
            }
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    private async Task<SqliteConnection> OpenRawAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await WaitForLocksAsync(connection, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Makes SQLite itself wait for a lock another connection holds. The library's own retry covers only the start of a
    /// statement, not the commit at the end of one that returns rows.
    /// </summary>
    private static async Task WaitForLocksAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA busy_timeout = {(int)LockWait.TotalMilliseconds};";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
