using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery;
using Odyssey.Orchestration.Discovery.Models;

namespace Odyssey.OpenCli.Commands.Discover;

/// <summary>
/// What one <c>ody discover</c> run writes: the integrations with their occurrences and the transitive packages,
/// each with the feed it comes from, and, after the review, the saved integrations' enrichment sources.
/// </summary>
internal sealed class DiscoveryPersistence(
    OdysseyWorkspace workspace,
    ILocalStore store,
    TransitivePackageStore transitivePackages,
    FeedResolverFactory feedResolvers,
    EnrichmentSourceBackfill enrichmentBackfill)
{
    /// <summary>
    /// Saves the run's integrations, then its transitive packages, as two store steps. Returns the saved
    /// integrations, or the first failed step's exit code.
    /// </summary>
    public async Task<StepResult<IReadOnlyList<InventoryEntry>>> SaveAsync(
        CommandStep steps,
        RepositoryDiscovery discovery,
        DiscoveryFilter filter,
        DateTime stamp,
        CancellationToken cancellationToken)
    {
        var feeds = feedResolvers.Create();
        var persisted = await steps.TryStoreAsync(
            workspace, "save integrations", ct => PersistAsync(discovery.Integrations, feeds, stamp, ct), cancellationToken)
            .ConfigureAwait(false);
        if (persisted.Failed(out _))
        {
            return persisted;
        }

        var transitiveSaved = await steps.TryStoreAsync(
            workspace,
            "save transitive packages",
            ct => PersistTransitiveAsync(discovery, filter, feeds.FailClosed(), ct),
            cancellationToken).ConfigureAwait(false);
        return transitiveSaved.Failed(out var exitCode)
            ? new StepResult<IReadOnlyList<InventoryEntry>>(exitCode, [])
            : persisted;
    }

    public Task BackfillEnrichmentSourcesAsync(IReadOnlyList<InventoryEntry> persisted, DateTime stamp, CancellationToken cancellationToken) =>
        enrichmentBackfill.RunAsync(persisted, stamp, cancellationToken);

    private async Task<IReadOnlyList<InventoryEntry>> PersistAsync(
        IReadOnlyList<ConsolidatedIntegration> consolidated,
        FeedResolver feeds,
        DateTime stamp,
        CancellationToken cancellationToken)
    {
        var persisted = new List<InventoryEntry>(consolidated.Count);
        foreach (var integration in consolidated)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var stored = await store.UpsertIntegrationAsync(ToEntry(integration, feeds, stamp), cancellationToken)
                .ConfigureAwait(false);
            await store.ReplaceOccurrencesAsync(stored.Id, ToOccurrences(integration, stored.Id), cancellationToken)
                .ConfigureAwait(false);

            persisted.Add(stored);
        }

        return persisted;
    }

    private static InventoryEntry ToEntry(ConsolidatedIntegration integration, FeedResolver feeds, DateTime stamp) =>
        new()
        {
            Ecosystem = integration.Ecosystem,
            Identifier = integration.Identifier,
            ResolvedVersion = integration.ResolvedVersion,
            DiscoveredAt = stamp,
            UpdatedAt = stamp,
            Metadata = integration.Metadata,
            ResolvedFeedUrl = feeds.Resolve(
                integration.Ecosystem,
                integration.Identifier,
                [.. integration.Occurrences.Select(o => o.ManifestPath)]),
        };

    private static List<OccurrenceRecord> ToOccurrences(ConsolidatedIntegration integration, Guid integrationId) =>
        integration.Occurrences
            .Select(o => new OccurrenceRecord
            {
                IntegrationId = integrationId,
                ManifestPath = o.ManifestPath,
                Constraint = o.Constraint,
                ResolvedVersion = o.ResolvedVersion,
                IsFrozen = o.IsFrozen,
                Metadata = o.Metadata,
            })
            .ToList();

    private async Task PersistTransitiveAsync(
        RepositoryDiscovery discovery,
        DiscoveryFilter filter,
        FeedResolver feeds,
        CancellationToken cancellationToken)
    {
        var packages = discovery.TransitivePackages
            .Select(p => new TransitivePackageRecord(
                p.Ecosystem, p.Identifier, p.Version, p.LockFiles, feeds.Resolve(p.Ecosystem, p.Identifier, p.LockFiles)))
            .ToList();

        await transitivePackages.ReplaceAsync(
                filter, packages, discovery.LockedEcosystems, discovery.FailedLockEcosystems, cancellationToken)
            .ConfigureAwait(false);
    }
}
