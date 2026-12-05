namespace Odyssey.Npm.Discovery;

/// <summary>The registry routing read from a repository's <c>.npmrc</c> files.</summary>
public sealed class NpmSourceMap
{
    /// <summary>The <c>registry=</c> value, or the public npm registry when unset.</summary>
    internal string DefaultRegistry { get; init; } = NpmEcosystem.DefaultRegistryUrl;

    /// <summary>
    /// <c>@scope:registry=</c> lines: lowercased scope with its <c>@</c> (e.g. <c>@acme</c>) to registry URL.
    /// </summary>
    internal IReadOnlyDictionary<string, string> ScopedRegistries { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// True when an <c>.npmrc</c> on the path could not be read, so a private routing it held is missing here.
    /// </summary>
    public bool ReadFailed { get; init; }

    /// <summary>
    /// The registry for <paramref name="packageId"/>: its scope's registry when one is set, otherwise
    /// <see cref="DefaultRegistry"/>.
    /// </summary>
    public string ResolveUrl(string packageId)
    {
        if (!string.IsNullOrEmpty(packageId) && packageId[0] == '@')
        {
            var slash = packageId.IndexOf('/');
            if (slash > 0)
            {
                var scope = packageId[..slash].ToLowerInvariant();
                if (ScopedRegistries.TryGetValue(scope, out var url) && !string.IsNullOrEmpty(url))
                    return url;
            }
        }

        return DefaultRegistry;
    }
}
