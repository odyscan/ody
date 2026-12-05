namespace Odyssey.OpenCli.Repl;

/// <summary>The data shown in the status bar: the product version and the active workspace.</summary>
internal sealed record ReplStatus(string Version, string Workspace)
{
    /// <summary>The workspace path with the home directory shortened to <c>~</c>.</summary>
    public string DisplayWorkspace => ShortenHome(Workspace);

    private static StringComparison FileSystemPathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    internal static string ShortenHome(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return path;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home))
        {
            return path;
        }

        var comparison = FileSystemPathComparison;

        if (path.Equals(home, comparison))
        {
            return "~";
        }

        var prefix = home.EndsWith(Path.DirectorySeparatorChar) ? home : home + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, comparison)
            ? "~" + Path.DirectorySeparatorChar + path[prefix.Length..]
            : path;
    }
}
