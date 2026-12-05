using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Consolidates the npm file discoverers' results into one integration per package name, and stamps the
/// lock file type and Node version.
/// </summary>
internal sealed class NpmEcosystemDiscoverer(
    [FromKeyedServices(NpmEcosystem.Key)] IEnumerable<IProjectFileDiscoverer> discoverers,
    ILogger<NpmEcosystemDiscoverer> logger)
    : EcosystemDiscovererBase(discoverers, NpmTelemetry.Source, NpmTelemetry.DiscoverSpanName, logger)
{
    public override string Ecosystem => NpmEcosystem.Key;

    /// <summary>
    /// Stamps <c>npm.lockFileType</c> (the repository's package manager) on every integration, and
    /// <c>npm.nodeVersion</c> (from the nearest <c>.nvmrc</c>/<c>.node-version</c>) on each occurrence.
    /// </summary>
    protected override IReadOnlyList<ConsolidatedIntegration> EnrichConsolidated(
        IReadOnlyList<ConsolidatedIntegration> consolidated,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        IReadOnlyList<EnvironmentContextFile> environmentContexts)
    {
        var lockFileType = DetectLockFileType(snapshots);
        var nodeVersionByDirectory = NearestAncestorContextResolver.BuildDirectoryMap(
            environmentContexts.OrderByDescending(IsNvmrc));

        if (lockFileType is null && nodeVersionByDirectory.Count == 0)
            return consolidated;

        return consolidated
            .Select(c => c with
            {
                Occurrences = StampNodeVersions(c.Occurrences, nodeVersionByDirectory),
                Metadata = lockFileType is null
                    ? c.Metadata
                    : NpmOccurrenceMetadata.WithLockFileType(c.Metadata, lockFileType),
            })
            .ToList();
    }

    private static IReadOnlyList<IntegrationOccurrence> StampNodeVersions(
        IReadOnlyList<IntegrationOccurrence> occurrences,
        IReadOnlyDictionary<string, string> nodeVersionByDirectory)
    {
        if (nodeVersionByDirectory.Count == 0)
            return occurrences;

        return occurrences
            .Select(o =>
            {
                var nodeVersion = NearestAncestorContextResolver.Resolve(nodeVersionByDirectory, o.ManifestPath);
                return nodeVersion is null
                    ? o
                    : o with { Metadata = NpmOccurrenceMetadata.WithNodeVersion(o.Metadata, nodeVersion) };
            })
            .ToList();
    }

    private static bool IsNvmrc(EnvironmentContextFile context) =>
        string.Equals(Path.GetFileName(context.FilePath), ".nvmrc", StringComparison.OrdinalIgnoreCase);

    private static string? DetectLockFileType(IReadOnlyList<DiscoveredIntegration> snapshots)
    {
        var types = snapshots
            .Select(s => NpmOccurrenceMetadata.ReadLockFileType(s.Metadata))
            .Where(t => t is not null)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return types.Count == 1 ? types[0] : null;
    }
}
