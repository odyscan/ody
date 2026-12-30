using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm;
using Odyssey.Npm.Discovery;
using Odyssey.NuGet;
using Odyssey.NuGet.Discovery;
using Odyssey.Orchestration.Discovery.Models;

namespace Odyssey.Orchestration.Discovery;

/// <summary>Resolves a package's feed from the config nearest its files, reading each directory's config once.</summary>
/// <remarks>
/// <see cref="FailClosed"/> maps an unreadable config, which may have named a private feed, to
/// <see cref="UnreadableConfigFeed"/>. Use it for transitive packages; an integration keeps the default so
/// its version check still runs.
/// </remarks>
public sealed class FeedResolver
{
    /// <summary>Not a URL, so no registry counts it as public and the package is kept private.</summary>
    internal const string UnreadableConfigFeed = "unreadable-config";

    private static readonly Ecosystems Registries = new([new NuGetEcosystem(), new NpmEcosystem()]);

    private readonly string _scanRoot;
    private readonly Func<string, NuGetSourceMap> _nuGetSources;
    private readonly Func<string, NpmSourceMap> _npmSources;
    private readonly Func<string, IReadOnlyList<string>, string> _resolveNuGet;
    private readonly Func<string, IReadOnlyList<string>, string> _resolveNpm;

    public FeedResolver(string scanRoot, NuGetConfigReader nuGetReader, NpmConfigReader npmReader)
        : this(
            scanRoot,
            ReadOncePerDirectory((nuGetReader ?? throw new ArgumentNullException(nameof(nuGetReader))).ReadSources),
            ReadOncePerDirectory((npmReader ?? throw new ArgumentNullException(nameof(npmReader))).ReadSources),
            failClosed: false)
    {
    }

    private FeedResolver(
        string scanRoot, Func<string, NuGetSourceMap> nuGetSources, Func<string, NpmSourceMap> npmSources, bool failClosed)
    {
        _scanRoot = scanRoot;
        _nuGetSources = nuGetSources;
        _npmSources = npmSources;
        _resolveNuGet = Build(scanRoot, NuGetEcosystem.Key, NuGetEcosystem.DefaultRegistryUrl, nuGetSources,
            (map, id) => failClosed && map.ReadFailed ? UnreadableConfigFeed : map.ResolveUrl(id));
        _resolveNpm = Build(scanRoot, NpmEcosystem.Key, NpmEcosystem.DefaultRegistryUrl, npmSources,
            (map, id) => failClosed && map.ReadFailed ? UnreadableConfigFeed : map.ResolveUrl(id));
    }

    /// <summary>This resolver, failing closed on an unreadable config. It shares the configs already read.</summary>
    public FeedResolver FailClosed() => new(_scanRoot, _nuGetSources, _npmSources, failClosed: true);

    /// <summary>
    /// The feed for <paramref name="identifier"/>, declared in <paramref name="files"/> (repo-relative). Empty for
    /// an ecosystem with no registry feed.
    /// </summary>
    public string Resolve(string ecosystem, string identifier, IReadOnlyList<string> files)
    {
        if (ecosystem.IsEcosystem(NuGetEcosystem.Key))
            return _resolveNuGet(identifier, files);
        if (ecosystem.IsEcosystem(NpmEcosystem.Key))
            return _resolveNpm(identifier, files);
        return string.Empty;
    }

    /// <summary>
    /// Each package version no integration covers, with its feed. The feed comes from every file that names the
    /// package at any version: a private feed set up beside one project makes the name private everywhere.
    /// </summary>
    public IReadOnlyList<(TransitivePackage Package, string FeedUrl)> ResolveUncovered(RepositoryDiscovery discovery)
    {
        ArgumentNullException.ThrowIfNull(discovery);

        var tracked = discovery.Integrations.SelectMany(
            i => i.Occurrences.Select(o => o.ManifestPath).Concat(i.LockFiles),
            (i, path) => (Key: Key(i.Ecosystem, i.Identifier), Path: path));
        var named = discovery.TransitivePackages.SelectMany(
            p => p.Files, (p, path) => (Key: Key(p.Ecosystem, p.Identifier), Path: path));
        var filesByPackage = tracked.Concat(named).ToLookup(f => f.Key, f => f.Path);

        return
        [
            .. discovery.TransitivePackages.Select(p => (p, Resolve(
                p.Ecosystem, p.Identifier, [.. filesByPackage[Key(p.Ecosystem, p.Identifier)].Distinct(StringComparer.Ordinal)]))),
        ];

        static (string Ecosystem, string Identifier) Key(string ecosystem, string identifier) =>
            (ecosystem.ToUpperInvariant(), identifier.ToUpperInvariant());
    }

    /// <summary>
    /// Whether <paramref name="feedUrl"/> is <paramref name="ecosystem"/>'s public registry; never for
    /// <see cref="UnreadableConfigFeed"/> or an ecosystem with no registry feed.
    /// </summary>
    public bool IsPublicFeed(string ecosystem, string feedUrl) => Registries.IsPublicFeed(ecosystem, feedUrl);

    private static Func<string, TMap> ReadOncePerDirectory<TMap>(Func<string, TMap> readSources)
    {
        var maps = new Dictionary<string, TMap>(StringComparer.OrdinalIgnoreCase);
        return directory => maps.TryGetValue(directory, out var cached) ? cached : maps[directory] = readSources(directory);
    }

    private static Func<string, IReadOnlyList<string>, string> Build<TMap>(
        string scanRoot,
        string ecosystem,
        string defaultUrl,
        Func<string, TMap> sources,
        Func<TMap, string, string> resolveUrl) =>
        PathAwareSourceResolver.Build(scanRoot, defaultUrl,
            url => Registries.IsPublicFeed(ecosystem, url),
            (directory, identifier) => resolveUrl(sources(directory), identifier));
}
