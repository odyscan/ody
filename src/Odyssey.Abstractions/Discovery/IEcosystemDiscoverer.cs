namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One ecosystem's discoverer: routes files to its <see cref="IProjectFileDiscoverer"/>s, applies cross-file rules
/// such as lock files, and consolidates to one integration per <c>(ecosystem, identifier)</c>. Called once with the
/// whole file set, so work that sends requests belongs after consolidation, once per package.
/// </summary>
public interface IEcosystemDiscoverer
{
    /// <summary>The ecosystem key, such as <c>nuget</c>; its file discoverers are registered under it.</summary>
    string Ecosystem { get; }

    /// <summary>
    /// This ecosystem's integrations and transitive packages, from the files its parsers claim.
    /// <paramref name="fileKeys"/> holds every file key that matched some ecosystem's manifest patterns.
    /// <paramref name="provider"/> reads the files; it caches, so a file two ecosystems claim is read once.
    /// </summary>
    Task<EcosystemDiscovery> DiscoverAsync(
        IReadOnlyList<string> fileKeys,
        IDiscoveryFileProvider provider,
        CancellationToken ct = default);
}
