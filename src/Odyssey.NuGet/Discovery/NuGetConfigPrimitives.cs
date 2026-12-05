using System.Xml.Linq;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>
/// The <c>nuget.config</c> reading shared by <see cref="NuGetConfigReader"/> and
/// <see cref="NuGetCredentialReader"/>, so the two agree on what counts as a configured source.
/// </summary>
internal static class NuGetConfigPrimitives
{
    /// <summary>Walked upward from the repository; the nearest wins.</summary>
    public static readonly string[] ConfigFileNames =
    [
        "nuget.config",
        ".nuget/NuGet.Config"
    ];

    private static readonly string[] UserConfigRelativePaths =
    [
        "NuGet/NuGet.Config",
        ".nuget/NuGet/NuGet.Config"
    ];

    /// <summary>
    /// The injected directory, otherwise <c>APPDATA</c> (Windows) or <c>HOME</c>. Null or empty means no user
    /// config layer.
    /// </summary>
    public static string? DefaultUserConfigDirectory(string? injected) =>
        ConfigFileWalk.UserConfigDirectory(injected, "APPDATA", "HOME");

    extension(IFileSystem fileSystem)
    {
        public IEnumerable<string> UserNuGetConfigPaths(string? userConfigDirectory) =>
            fileSystem.ExistingPathsUnder(userConfigDirectory, UserConfigRelativePaths);
    }

    extension(IEnumerable<XElement> addElements)
    {
        /// <summary>
        /// Maps <c>&lt;add key value&gt;</c> elements by key, ignoring case. Elements missing either attribute
        /// are skipped.
        /// </summary>
        public Dictionary<string, string> LastWinsByKeyAttribute()
        {
            var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var element in addElements)
            {
                if ((string?)element.Attribute("key") is { } key && (string?)element.Attribute("value") is { } value)
                    entries[key] = value;
            }

            return entries;
        }
    }

    extension(XDocument doc)
    {
        /// <summary>Maps each <c>&lt;packageSources&gt;</c> source name to its URL, ignoring case.</summary>
        /// <remarks>
        /// The last entry wins a repeated key, as in NuGet. <c>ToDictionary</c> would throw instead, so any
        /// change to the repository could break the scan with a duplicate key.
        /// </remarks>
        public Dictionary<string, string> ParsePackageSources() =>
            doc.Descendants("packageSources")
                .SelectMany(ps => ps.Elements("add"))
                .LastWinsByKeyAttribute();

        /// <summary>
        /// Source names turned off by <c>&lt;disabledPackageSources&gt;</c>, ignoring case. NuGet never restores
        /// from them.
        /// </summary>
        public HashSet<string> ParseDisabledSourceKeys() =>
            doc.Descendants("disabledPackageSources")
                .SelectMany(d => d.Elements("add"))
                .Where(el => string.Equals((string?)el.Attribute("value"), "true", StringComparison.OrdinalIgnoreCase))
                .Select(el => (string?)el.Attribute("key"))
                .Where(key => key is not null)
                .Select(key => key!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
