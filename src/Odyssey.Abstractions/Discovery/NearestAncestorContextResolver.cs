namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Finds an occurrence's context value, such as its Node version, from the nearest directory at or above
/// its manifest that has one.
/// </summary>
public static class NearestAncestorContextResolver
{
    /// <summary>
    /// A <c>directory → value</c> map for <see cref="Resolve"/>. The first file in a directory wins, so order
    /// the input when one file outranks another (npm prefers <c>.nvmrc</c> over <c>.node-version</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string> BuildDirectoryMap(
        IEnumerable<EnvironmentContextFile> contexts)
    {
        ArgumentNullException.ThrowIfNull(contexts);

        var byDirectory = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var context in contexts)
            byDirectory.TryAdd(DirectoryOf(context.FilePath), context.Value);

        return byDirectory;
    }

    /// <summary>
    /// The value of the nearest directory at or above <paramref name="manifestPath"/>, or null.
    /// <paramref name="valuesByDirectory"/> maps repository-relative directories, separated by <c>/</c> with the root
    /// as empty, to their value.
    /// </summary>
    public static string? Resolve(IReadOnlyDictionary<string, string> valuesByDirectory, string manifestPath)
    {
        if (valuesByDirectory.Count == 0)
            return null;

        var directory = DirectoryOf(manifestPath);

        while (true)
        {
            if (valuesByDirectory.TryGetValue(directory, out var value))
                return value;

            if (directory.Length == 0)
                return null;

            directory = ParentOf(directory);
        }
    }

    /// <summary>
    /// The directory of a repository-relative path, with <c>/</c> separators and the root as empty, keyed
    /// as <see cref="Resolve"/> walks.
    /// </summary>
    internal static string DirectoryOf(string filePath)
    {
        var normalized = filePath.Replace('\\', '/');
        var lastSlash = normalized.LastIndexOf('/');
        return lastSlash < 0 ? string.Empty : normalized[..lastSlash];
    }

    private static string ParentOf(string directory)
    {
        var lastSlash = directory.LastIndexOf('/');
        return lastSlash < 0 ? string.Empty : directory[..lastSlash];
    }
}
