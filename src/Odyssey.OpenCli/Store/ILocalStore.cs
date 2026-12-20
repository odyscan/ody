using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The integration inventory in <c>.ody/ody.db</c>, keyed by <c>(ecosystem, identifier)</c>, with each
/// integration's occurrences and enrichment sources. Advisories, change reports and transitive packages have
/// their own stores; the known versions are reached through <see cref="IScanStore"/>.
/// </summary>
/// <remarks>Safe as a singleton within one process. Two processes on one repository are not supported.</remarks>
internal interface ILocalStore
{
    /// <summary>
    /// Opens the SQLite file (creating it if needed) and applies the schema now. Optional, since the first
    /// read or write does the same; commands call it to report an unusable workspace up front. Any call creates
    /// <c>.ody/</c>, so a read-only command that must leave an unscanned folder untouched checks
    /// <see cref="OdysseyWorkspace.Exists"/> first.
    /// </summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts the integration, or updates the row with the same <c>(ecosystem, identifier)</c>. Returns the
    /// stored entry, whose <see cref="InventoryEntry.Id"/> may differ from <paramref name="entry"/>'s. Use the
    /// returned id for later writes, or the foreign key into <c>integrations</c> rejects them.
    /// </summary>
    Task<InventoryEntry> UpsertIntegrationAsync(InventoryEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the integration's occurrence rows with <paramref name="occurrences"/> in one transaction, so
    /// an occurrence gone since the last <c>discover</c> is removed. No uniqueness is enforced: callers
    /// de-duplicate first, as <c>OccurrenceConsolidator</c> does.
    /// </summary>
    Task ReplaceOccurrencesAsync(Guid integrationId, IReadOnlyList<OccurrenceRecord> occurrences, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the integration's occurrences ordered by manifest path, with occurrences of one path kept
    /// in the order they were written.
    /// </summary>
    Task<IReadOnlyList<OccurrenceRecord>> ListOccurrencesAsync(Guid integrationId, CancellationToken cancellationToken = default);

    /// <summary>Returns every integration in the inventory.</summary>
    Task<IReadOnlyList<InventoryEntry>> ListIntegrationsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns every integration that passes <paramref name="filter"/>, with the rules discovery applies.
    /// <c>ody discover --prune</c> uses it so a scoped run never deletes integrations outside its filter.
    /// </summary>
    Task<IReadOnlyList<InventoryEntry>> ListIntegrationsAsync(DiscoveryFilter filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the integrations with the given ids, with their occurrences and version rows. An empty
    /// collection is a no-op.
    /// </summary>
    /// <returns>The number of integration rows deleted.</returns>
    Task<int> DeleteIntegrationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets <c>is_tracked</c> for the integrations with the given ids. The only write path for it:
    /// <c>discover</c>'s upsert never changes the flag. An empty collection is a no-op.
    /// </summary>
    /// <returns>The number of integration rows updated.</returns>
    Task<int> SetTrackingAsync(IReadOnlyCollection<Guid> ids, bool tracked, CancellationToken cancellationToken = default);

    /// <summary>Finds an integration by its stored <see cref="InventoryEntry.Id"/>, or <c>null</c>.</summary>
    Task<InventoryEntry?> FindIntegrationByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the integration's enrichment sources with <paramref name="sources"/> and sets
    /// <see cref="InventoryEntry.EnrichmentSourcesDiscoveredAt"/> to <paramref name="discoveredAt"/>, in one
    /// transaction. An empty list still clears the rows and sets the stamp, which stops re-resolution: a caller
    /// that cannot tell a real "no sources" from a failed lookup skips the call, so the next run retries.
    /// </summary>
    Task SaveEnrichmentSourcesAsync(Guid integrationId, IReadOnlyList<DiscoveredEnrichmentSource> sources, DateTime discoveredAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a lookup found no enrichment source, by setting
    /// <see cref="InventoryEntry.EnrichmentSourcesDiscoveredAt"/> to <paramref name="lookedUpAt"/>, unless sources
    /// were saved meanwhile: an empty answer must not hide what another lookup found.
    /// </summary>
    Task MarkNoEnrichmentSourcesFoundAsync(Guid integrationId, DateTime lookedUpAt, CancellationToken cancellationToken = default);

    /// <summary>Returns the integration's enrichment sources, ordered by URL.</summary>
    Task<IReadOnlyList<DiscoveredEnrichmentSource>> ListEnrichmentSourcesAsync(Guid integrationId, CancellationToken cancellationToken = default);
}
