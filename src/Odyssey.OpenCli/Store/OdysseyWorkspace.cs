using Microsoft.Extensions.Logging;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The paths of the <c>.ody/</c> workspace inside a repository, which holds the SQLite database. Creating
/// an instance does not touch disk.
/// </summary>
internal sealed class OdysseyWorkspace
{
    public const string WorkspaceFolderName = ".ody";

    public const string DatabaseFileName = "odyssey.db";

    /// <summary>Where change reports lived as Markdown files before schema 15.</summary>
    private const string LegacyReportsFolderName = "reports";

    /// <summary>
    /// Creates a workspace rooted at <paramref name="repositoryRoot"/>, absolute or relative, which need not
    /// exist yet.
    /// </summary>
    public OdysseyWorkspace(string repositoryRoot)
    {
        ArgumentNullException.ThrowIfNull(repositoryRoot);
        if (string.IsNullOrWhiteSpace(repositoryRoot))
        {
            throw new ArgumentException("Repository root must not be blank.", nameof(repositoryRoot));
        }

        RepositoryRoot = Path.GetFullPath(repositoryRoot);
        WorkspaceDirectory = Path.Combine(RepositoryRoot, WorkspaceFolderName);
        DatabasePath = Path.Combine(WorkspaceDirectory, DatabaseFileName);
        LegacyReportsDirectory = Path.Combine(WorkspaceDirectory, LegacyReportsFolderName);
    }

    public string RepositoryRoot { get; }

    public string WorkspaceDirectory { get; }

    public string DatabasePath { get; }

    /// <summary>
    /// Whether <c>.ody/</c> exists. Unlike opening the store, checking creates nothing. It checks the folder,
    /// because <see cref="File.Exists(string)"/> is also <c>false</c> for a database it may not read.
    /// </summary>
    public bool Exists => Directory.Exists(WorkspaceDirectory);

    internal string LegacyReportsDirectory { get; }

    /// <summary>
    /// Creates <see cref="WorkspaceDirectory"/> if missing. The store creates the database on first open.
    /// </summary>
    public void EnsureCreated() => Directory.CreateDirectory(WorkspaceDirectory);

    /// <summary>Best effort: a folder that cannot be removed is logged and left, never a failed open.</summary>
    internal void RemoveLegacyReportsDirectory(ILogger logger)
    {
        if (!Directory.Exists(LegacyReportsDirectory))
        {
            return;
        }

        try
        {
            Directory.Delete(LegacyReportsDirectory, recursive: true);
            logger.LogInformation("Removed the old change-report folder {Directory}; reports now live in the workspace database.", LegacyReportsDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to remove the old change-report folder {Directory}; leaving it in place.", LegacyReportsDirectory);
        }
    }
}
