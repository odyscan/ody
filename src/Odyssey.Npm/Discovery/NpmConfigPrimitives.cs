using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// <c>.npmrc</c> reading shared by <see cref="NpmConfigReader"/> and <see cref="NpmCredentialReader"/>, so
/// the two cannot disagree on what counts as an entry.
/// </summary>
internal static class NpmConfigPrimitives
{
    public const string ConfigFileName = ".npmrc";

    public static readonly string[] ConfigFileNames = [ConfigFileName];

    public const string DefaultRegistryKey = "registry";

    public const string ScopedRegistrySuffix = ":registry";

    extension(string key)
    {
        /// <summary>Whether the key routes packages to a registry: <c>registry</c> or <c>@scope:registry</c>.</summary>
        /// <remarks>
        /// npm ignores a scope key without the leading <c>@</c>, so <c>foo:registry</c> routes nothing and
        /// must not count as the author naming that host.
        /// </remarks>
        public bool IsRegistryDeclaration() =>
            key.Equals(DefaultRegistryKey, StringComparison.OrdinalIgnoreCase)
            || (key.StartsWith('@') && key.EndsWith(ScopedRegistrySuffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The directory of the user-level <c>~/.npmrc</c>: the injected value, else the OS home directory.
    /// Null or empty means no user config.
    /// </summary>
    public static string? DefaultUserConfigDirectory(string? injected) =>
        ConfigFileWalk.UserConfigDirectory(injected, "USERPROFILE", "HOME");

    extension(string content)
    {
        /// <summary>Yields each non-comment <c>key=value</c> line, with quotes stripped from the value.</summary>
        public IEnumerable<(string Key, string Value)> EnumerateNpmrcEntries()
        {
            foreach (var rawLine in content.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#')
                    continue;

                var eq = line.IndexOf('=');
                if (eq < 0)
                    continue;

                var key = line[..eq].Trim();
                var value = StripQuotes(line[(eq + 1)..].Trim());
                yield return (key, value);
            }
        }
    }

    extension(IFileSystem fileSystem)
    {
        public IEnumerable<string> UserNpmrcPaths(string? userConfigDirectory) =>
            fileSystem.ExistingPathsUnder(userConfigDirectory, [ConfigFileName]);
    }

    private static string StripQuotes(string value) =>
        value.Length >= 2
        && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\''))
            ? value[1..^1]
            : value;
}
