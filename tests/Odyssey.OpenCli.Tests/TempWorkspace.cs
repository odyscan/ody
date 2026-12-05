using Microsoft.Data.Sqlite;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests;

/// <summary>A throwaway repository root and its <see cref="OdysseyWorkspace"/>.</summary>
internal sealed class TempWorkspace : IDisposable
{
    private TempWorkspace(string root)
    {
        Root = root;
        Workspace = new OdysseyWorkspace(root);
    }

    public string Root { get; }

    public OdysseyWorkspace Workspace { get; }

    /// <summary>A temp root named by <paramref name="prefix"/>, so a leaked one points back at its test.</summary>
    public static TempWorkspace Create(string prefix)
    {
        var root = Path.Combine(Path.GetTempPath(), prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new TempWorkspace(root);
    }

    public string ConnectionString => SqliteWorkspaceConnection.BuildConnectionString(Workspace);

    /// <summary>Runs raw SQL against this workspace's database, for state no store method can produce.</summary>
    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Makes the database look one schema version old, so the next store's first open resets it.</summary>
    public Task LowerSchemaVersionAsync() =>
        ExecuteAsync("UPDATE schema_version SET version = version - 1 WHERE id = 1;");

    public void Dispose()
    {
        ClearConnectionPool();

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>
    /// On Windows a pooled handle locks the file and the delete fails. The pool is keyed on the connection
    /// string, so parallel tests keep theirs.
    /// </summary>
    private void ClearConnectionPool()
    {
        using var connection = new SqliteConnection(ConnectionString);
        SqliteConnection.ClearPool(connection);
    }
}
