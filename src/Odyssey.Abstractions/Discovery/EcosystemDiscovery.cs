namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// What one ecosystem found in a repository: one integration per declared <c>(ecosystem, identifier)</c>, and the
/// package versions no integration covers. Without a lock file (<c>HasLockFile</c> false) that list has only
/// declared versions, and the packages behind them are unknown. <c>LockFileFailed</c> means that list is partial and must not replace a stored one;
/// <c>ManifestFailed</c> means integrations may be missing, so none of this ecosystem's may be pruned as absent.
/// </summary>
public sealed record EcosystemDiscovery(
    IReadOnlyList<ConsolidatedIntegration> Integrations,
    IReadOnlyList<TransitivePackage> TransitivePackages,
    bool HasLockFile,
    bool LockFileFailed = false)
{
    /// <summary>The repository-relative manifests that could not be read or parsed.</summary>
    public IReadOnlyList<string> FailedManifests { get; init; } = [];

    public bool ManifestFailed => FailedManifests.Count > 0;
}
