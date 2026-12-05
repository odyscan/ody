using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// Loads the stored inventory as a tracking-review baseline and writes back the review's tracking changes.
/// </summary>
internal static class LocalStoreTrackingExtensions
{
    extension(ILocalStore store)
    {
        /// <summary>
        /// Every stored integration in <paramref name="filter"/>'s scope as a <see cref="PersistedIntegration"/>,
        /// with its occurrences.
        /// </summary>
        public async Task<IReadOnlyList<PersistedIntegration>> LoadBaselineAsync(
            DiscoveryFilter filter,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(filter);

            var entries = await store.ListIntegrationsAsync(filter, cancellationToken).ConfigureAwait(false);
            var baseline = new List<PersistedIntegration>(entries.Count);

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var occurrences = await store.ListOccurrencesAsync(entry.Id, cancellationToken).ConfigureAwait(false);

                var occurrenceDetail = occurrences
                    .Select(o => new IntegrationOccurrence(
                        o.ManifestPath, o.Constraint, o.ResolvedVersion, o.IsFrozen, o.Metadata))
                    .ToList();

                baseline.Add(new PersistedIntegration(
                    entry.Ecosystem,
                    entry.Identifier,
                    entry.ResolvedVersion,
                    entry.IsTracked,
                    occurrences.Select(o => o.IsFrozen).ToFrozenState(),
                    occurrences.Select(o => o.ManifestPath).DistinctOrdered(),
                    occurrenceDetail,
                    entry.Metadata));
            }

            return baseline;
        }

        /// <summary>
        /// Writes a review's tracking changes, one store write per target state. A change whose integration
        /// is gone (for example pruned in the same run) is skipped.
        /// </summary>
        public async Task ApplyTrackingChangesAsync(
            IReadOnlyList<TrackingChange> changes,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(changes);
            if (changes.Count == 0)
                return;

            var idByKey = (await store.ListIntegrationsAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(e => (e.Ecosystem, e.Identifier), e => e.Id);

            foreach (var group in changes.GroupBy(c => c.IsTracked))
            {
                var ids = group
                    .Where(c => idByKey.ContainsKey((c.Ecosystem, c.Identifier)))
                    .Select(c => idByKey[(c.Ecosystem, c.Identifier)])
                    .ToList();

                if (ids.Count > 0)
                    await store.SetTrackingAsync(ids, group.Key, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
