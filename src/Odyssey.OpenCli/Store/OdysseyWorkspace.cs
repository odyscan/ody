namespace Odyssey.OpenCli.Store;

/// <summary>
/// The paths of the <c>.ody/</c> workspace inside a repository, which holds the SQLite database. Creating
/// an instance does not touch disk.
/// </summary>
internal sealed class OdysseyWorkspace
{
    public const string WorkspaceFolderName = ".ody";

    public const string DatabaseFileName = "ody.db";

    private const string GitignoreFileName = ".gitignore";

    private const string IgnoreEverything = "*";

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
    }

    public string RepositoryRoot { get; }

    public string WorkspaceDirectory { get; }

    public string DatabasePath { get; }

    /// <summary>
    /// Whether <c>.ody/</c> exists. Unlike opening the store, checking creates nothing. It checks the folder,
    /// because <see cref="File.Exists(string)"/> is also <c>false</c> for a database it may not read.
    /// </summary>
    public bool Exists => Directory.Exists(WorkspaceDirectory);

    /// <summary>
    /// Creates <see cref="WorkspaceDirectory"/> and its <c>.gitignore</c> if missing, so the database and the logs
    /// stay out of git. The store creates the database on first open. A linked <c>.ody</c> may be another
    /// checkout's folder, so no <c>.gitignore</c> is written through the link.
    /// </summary>
    public void EnsureCreated()
    {
        var folder = Directory.CreateDirectory(WorkspaceDirectory);
        if (folder.LinkTarget is null)
        {
            TryCreateGitignore(Path.Combine(WorkspaceDirectory, GitignoreFileName));
        }
    }

    /// <summary>One step, so a <c>.gitignore</c> the user made in between is never overwritten.</summary>
    private static void TryCreateGitignore(string path)
    {
        try
        {
            using var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write));
            writer.WriteLine(IgnoreEverything);
        }
        catch (IOException) when (File.Exists(path))
        {
            return;
        }
    }
}
