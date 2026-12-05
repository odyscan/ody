using Microsoft.Data.Sqlite;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>A throwaway repository root and its <see cref="OdysseyWorkspace"/>.</summary>
// copy: of the unit suite's fixture; no shared test library references Odyssey.OpenCli
internal sealed class TempWorkspace : IDisposable
{
    private TempWorkspace(string root)
    {
        Root = root;
        Workspace = new OdysseyWorkspace(root);
    }

    public string Root { get; }

    public OdysseyWorkspace Workspace { get; }

    /// <param name="prefix">Names the temp directory, so a leaked one points back at its test.</param>
    public static TempWorkspace Create(string prefix)
    {
        var root = Path.Combine(Path.GetTempPath(), prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new TempWorkspace(root);
    }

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
        using var connection = new SqliteConnection(SqliteWorkspaceConnection.BuildConnectionString(Workspace));
        SqliteConnection.ClearPool(connection);
    }
}
