using Odyssey.Abstractions.Discovery;

namespace Odyssey.Orchestration.Discovery.Models;

/// <summary>What the discovery engine found across every in-scope ecosystem.</summary>
/// <param name="Integrations">One tracked integration per <c>(ecosystem, identifier)</c>, ordered by ecosystem then identifier.</param>
/// <param name="TransitivePackages">The resolved or declared pairs no integration covers in the same order then by version.</param>
/// <param name="LockedEcosystems">The in-scope ecosystems that had a lock file; any other has its transitive packages unknown.</param>
public sealed record RepositoryDiscovery(
    IReadOnlyList<ConsolidatedIntegration> Integrations,
    IReadOnlyList<TransitivePackage> TransitivePackages,
    IReadOnlyList<string> LockedEcosystems)
{
    /// <summary>The in-scope ecosystems whose lock file could not be read; their transitive packages are partial.</summary>
    public IReadOnlyList<string> FailedLockEcosystems { get; init; } = [];

    /// <summary>
    /// The in-scope ecosystems with a declaration manifest that could not be read or parsed; none of their
    /// integrations may be pruned as absent.
    /// </summary>
    public IReadOnlyList<string> FailedManifestEcosystems { get; init; } = [];

    /// <summary>
    /// The repository-relative manifests that could not be read or parsed; the versions they declared are unknown,
    /// not gone.
    /// </summary>
    public IReadOnlyList<string> FailedManifests { get; init; } = [];
}
