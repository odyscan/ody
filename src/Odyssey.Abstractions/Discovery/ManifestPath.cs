namespace Odyssey.Abstractions.Discovery;

/// <summary>What a manifest's repository-relative path says about which files it applies to.</summary>
internal static class ManifestPath
{
    private static readonly char[] Separators = ['/', '\\'];

    /// <summary>The folder with its trailing separator; empty for the repository root.</summary>
    public static string Folder(string path) => path[..(path.LastIndexOfAny(Separators) + 1)];

    /// <summary>The file's folder and each one above it, the repository root last.</summary>
    public static IEnumerable<string> FoldersAbove(string path)
    {
        for (var folder = Folder(path); folder.Length > 0; folder = Folder(folder[..^1]))
        {
            yield return folder;
        }

        yield return string.Empty;
    }

    /// <summary>A props file, which MSBuild applies to every project below it.</summary>
    public static bool IsSharedBySubfolders(string path) => path.EndsWith(".props", StringComparison.OrdinalIgnoreCase);

    public static bool IsMsBuild(string path) =>
        IsSharedBySubfolders(path) || path.EndsWith("proj", StringComparison.OrdinalIgnoreCase);
}
