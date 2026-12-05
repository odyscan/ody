namespace Odyssey.NuGet.Discovery;

public sealed class NuGetSourceMap
{
    internal IReadOnlyDictionary<string, string> Sources { get; init; } =
        new Dictionary<string, string>();

    /// <summary>Package source mapping: glob pattern → source URL.</summary>
    internal IReadOnlyDictionary<string, string> PackageMappings { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// The URL for a package no mapping matches when there is not exactly one source. nuget.org unless set.
    /// </summary>
    internal string DefaultSourceUrl { get; init; } = NuGetEcosystem.DefaultRegistryUrl;

    /// <summary>
    /// True when a config was found but could not be read, so the defaults may hide a private source it named.
    /// </summary>
    public bool ReadFailed { get; init; }

    private IReadOnlyList<KeyValuePair<string, string>>? _sortedMappings;

    /// <summary>
    /// Resolves the registry URL for <paramref name="packageId"/>: the longest matching mapping pattern, then
    /// the only configured source, then <see cref="DefaultSourceUrl"/>.
    /// </summary>
    public string ResolveUrl(string packageId)
    {
        if (PackageMappings.Count > 0)
        {
            _sortedMappings ??= [.. PackageMappings.OrderByDescending(kv => kv.Key.Length)];
            foreach (var (pattern, url) in _sortedMappings)
            {
                if (GlobMatches(pattern, packageId))
                    return url;
            }
        }

        if (Sources.Count == 1)
            return Sources.Values.First();

        return DefaultSourceUrl;
    }

    private static bool GlobMatches(string pattern, string input)
    {
        if (pattern == "*")
            return true;

        if (pattern.EndsWith(".*", StringComparison.Ordinal))
        {
            var prefix = pattern[..^2];
            return input.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase)
                   || input.Equals(prefix, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(pattern, input, StringComparison.OrdinalIgnoreCase);
    }
}
