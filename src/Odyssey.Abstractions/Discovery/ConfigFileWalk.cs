namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Finds config files (<c>.npmrc</c>, <c>nuget.config</c>) by walking up from the scanned root, as npm and
/// NuGet do, so a config above the root still applies.
/// </summary>
public static class ConfigFileWalk
{
    /// <summary>
    /// The directory of an ecosystem's user-level config: <paramref name="injected"/> when given, else the
    /// first of <paramref name="environmentVariables"/> that is set. Null means no user-level config.
    /// </summary>
    public static string? UserConfigDirectory(string? injected, params string[] environmentVariables) =>
        injected ?? environmentVariables
            .Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(value => !string.IsNullOrEmpty(value));

    extension(IFileSystem fileSystem)
    {
        /// <summary>
        /// The files among <paramref name="relativePaths"/> that exist under <paramref name="directory"/>.
        /// Separators become '/', because the injected directory may use either.
        /// </summary>
        public IEnumerable<string> ExistingPathsUnder(string? directory, IReadOnlyList<string> relativePaths)
        {
            if (string.IsNullOrEmpty(directory))
                yield break;

            var root = directory.Replace('\\', '/').TrimEnd('/');
            foreach (var relative in relativePaths)
            {
                var path = $"{root}/{relative}";
                if (fileSystem.FileExists(path))
                    yield return path;
            }
        }

        /// <summary>
        /// The contents of the files <see cref="EnumerateConfigPathsUpward"/> finds, read lazily. A read may
        /// throw, so callers guard the enumeration.
        /// </summary>
        public IEnumerable<string> EnumerateConfigContentsUpward(
            string repoRoot, IReadOnlyList<string> fileNames)
        {
            foreach (var path in fileSystem.EnumerateConfigPathsUpward(repoRoot, fileNames))
                yield return fileSystem.ReadAllText(path);
        }

        /// <summary>
        /// The paths of the existing <paramref name="fileNames"/> from <paramref name="repoRoot"/> up to the
        /// filesystem root: nearest directory first, then in <paramref name="fileNames"/> order. Paths, not
        /// contents, so a reader can skip one unreadable file and keep going.
        /// </summary>
        public IEnumerable<string> EnumerateConfigPathsUpward(
            string repoRoot, IReadOnlyList<string> fileNames)
        {
            for (string? current = WalkStart(repoRoot); current is not null; current = ParentOf(current))
            {
                foreach (var name in fileNames)
                {
                    var path = Combine(current, name);
                    if (fileSystem.FileExists(path))
                        yield return path;
                }
            }
        }
    }

    private const string CurrentDirectory = ".";

    private static string WalkStart(string repoRoot)
    {
        var start = repoRoot.TrimEnd('/', '\\');
        if (start.Length > 0)
            return start;

        return Path.IsPathRooted(repoRoot) ? Path.GetPathRoot(repoRoot)! : CurrentDirectory;
    }

    private static string? ParentOf(string current)
    {
        var parent = Path.GetDirectoryName(current)?.Replace('\\', '/');
        if (string.IsNullOrEmpty(parent))
            return current == CurrentDirectory || Path.IsPathRooted(current) ? null : CurrentDirectory;

        return parent == current ? null : parent;
    }

    private static string Combine(string directory, string name) =>
        directory == CurrentDirectory ? name : $"{directory.TrimEnd('/', '\\')}/{name}";
}
