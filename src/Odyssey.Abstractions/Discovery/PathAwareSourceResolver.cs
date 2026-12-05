namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Resolves a package's feed URL from the config nearest each manifest that declares it, so a
/// <c>.npmrc</c> or <c>nuget.config</c> below the scan root is honored. The first non-default feed wins;
/// only when every occurrence resolves to a default feed is the default URL returned.
/// </summary>
public static class PathAwareSourceResolver
{
    /// <summary>Builds a resolver from <c>(identifier, manifestPaths)</c> to the chosen feed URL.</summary>
    /// <param name="scanRoot">The scanned folder that manifest paths are relative to.</param>
    /// <param name="defaultUrl">The URL when no manifest's nearest config names a feed other than the default.</param>
    /// <param name="isDefaultFeed">Whether a resolved URL counts as the default feed. The caller decides.</param>
    /// <param name="resolveInDirectory">Resolves an identifier from the nearest config at or above a directory.</param>
    public static Func<string, IReadOnlyList<string>, string> Build(
        string scanRoot,
        string defaultUrl,
        Func<string, bool> isDefaultFeed,
        Func<string, string, string> resolveInDirectory)
    {
        ArgumentNullException.ThrowIfNull(isDefaultFeed);
        ArgumentNullException.ThrowIfNull(resolveInDirectory);

        return (identifier, manifestPaths) =>
        {
            foreach (var manifestPath in manifestPaths.DefaultIfEmpty(string.Empty))
            {
                var url = resolveInDirectory(OccurrenceDirectory(scanRoot, manifestPath), identifier);
                if (!string.IsNullOrEmpty(url) && !isDefaultFeed(url))
                    return url;
            }

            return defaultUrl;
        };
    }

    private static string OccurrenceDirectory(string scanRoot, string manifestPath) =>
        Path.Combine(scanRoot, NearestAncestorContextResolver.DirectoryOf(manifestPath));
}
