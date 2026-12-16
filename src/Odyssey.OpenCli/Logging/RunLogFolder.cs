using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Logging;

/// <summary>Where a run's log goes: the workspace's <c>.ody/logs</c>, or <c>~/.ody/logs</c> without one.</summary>
internal static class RunLogFolder
{
    public const string FolderName = "logs";

    /// <summary>Settable so tests keep their logs out of the user's home.</summary>
    internal static string UserDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        CredentialHostAllowlistSource.UserConfigFolderName,
        FolderName);

    /// <summary>
    /// A command never creates <c>.ody/</c> for its log: commands that find no workspace tell the user to run
    /// <c>discover</c>, and a folder made for a log would hide that. A cloned repository can link <c>.ody</c> or
    /// its <c>logs</c> anywhere, and pruning deletes there, so a link sends the log to the user's folder.
    /// </summary>
    public static string For(string repositoryRoot)
    {
        if (repositoryRoot.Length == 0)
        {
            return UserDirectory;
        }

        var workspace = new OdysseyWorkspace(repositoryRoot);
        var logs = Path.Combine(workspace.WorkspaceDirectory, FolderName);
        return workspace.Exists && !IsLink(workspace.WorkspaceDirectory) && !IsLink(logs) ? logs : UserDirectory;
    }

    private static bool IsLink(string folder) => new DirectoryInfo(folder).LinkTarget is not null;
}
