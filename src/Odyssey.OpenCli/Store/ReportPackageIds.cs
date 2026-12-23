using Microsoft.Data.Sqlite;
using Odyssey.OpenCli.Commands.Report;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The packages that have a change report, as <c>report show</c> takes them, for the shell to complete. It reads
/// on each keystroke, so it opens the store read-only itself, never creates one, and gives nothing at once
/// when another process holds the store.
/// </summary>
internal static class ReportPackageIds
{
    public static bool TryRead(OdysseyWorkspace workspace, out IReadOnlyList<string> packages)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        packages = [];
        if (!File.Exists(workspace.DatabasePath))
        {
            return false;
        }

        try
        {
            packages = [.. Read(workspace.DatabasePath).Where(ReportListTextWriter.IsSafeToType)];
            return true;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    private static List<string> Read(string databasePath)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 0,
        }.ToString();
        using var db = new SqliteConnection(connectionString);
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT DISTINCT ecosystem || ':' || identifier FROM change_reports ORDER BY 1;";
        using var reader = command.ExecuteReader();
        var packages = new List<string>();
        while (reader.Read())
        {
            packages.Add(reader.GetString(0));
        }

        return packages;
    }
}
