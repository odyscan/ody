namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// What one ecosystem found in a repository: one integration per declared <c>(ecosystem, identifier)</c>, and the
/// resolved packages no integration covers. Without a lock file (<c>HasLockFile</c> false) an empty transitive list
/// means unknown. <c>LockFileFailed</c> means that list is partial and must not replace a stored one;
/// <c>ManifestFailed</c> means integrations may be missing, so none of this ecosystem's may be pruned as absent.
/// </summary>
public sealed record EcosystemDiscovery(
    IReadOnlyList<ConsolidatedIntegration> Integrations,
    IReadOnlyList<TransitivePackage> TransitivePackages,
    bool HasLockFile,
    bool LockFileFailed = false,
    bool ManifestFailed = false);
