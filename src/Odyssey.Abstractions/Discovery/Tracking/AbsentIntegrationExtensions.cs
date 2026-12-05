namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>
/// Which stored integrations a <c>discover</c> walk no longer finds, and the review baseline once they are
/// pruned or untracked. The caller does the write.
/// </summary>
public static class AbsentIntegrationExtensions
{
    extension<T>(IEnumerable<T> stored)
    {
        /// <summary>
        /// The stored rows inside <paramref name="filter"/> whose key is not among <paramref name="discovered"/>.
        /// Keys match exactly. A row in one of <paramref name="failedManifestEcosystems"/> is never absent,
        /// since a manifest that failed to parse may declare it.
        /// </summary>
        public IReadOnlyList<T> AbsentFrom(
            IReadOnlyList<ConsolidatedIntegration> discovered,
            IReadOnlyCollection<string> failedManifestEcosystems,
            DiscoveryFilter filter,
            Func<T, (string Ecosystem, string Identifier)> key)
        {
            ArgumentNullException.ThrowIfNull(discovered);
            ArgumentNullException.ThrowIfNull(failedManifestEcosystems);
            ArgumentNullException.ThrowIfNull(filter);
            ArgumentNullException.ThrowIfNull(key);

            var found = discovered.Select(d => (d.Ecosystem, d.Identifier)).ToHashSet();
            var unsure = failedManifestEcosystems.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return stored
                .Where(row => key(row) is var k
                    && filter.Matches(k.Ecosystem, k.Identifier)
                    && !unsure.Contains(k.Ecosystem)
                    && !found.Contains(k))
                .ToList();
        }
    }

    extension(IReadOnlyList<PersistedIntegration> baseline)
    {
        /// <summary>
        /// The baseline after <paramref name="outcome"/>: pruned rows gone, untracked rows untracked.
        /// </summary>
        public IReadOnlyList<PersistedIntegration> After(AbsentOutcome outcome)
        {
            if (outcome.Resolution == AbsentResolution.Ignore || outcome.Keys.Count == 0)
                return baseline;

            var affected = outcome.Keys.ToHashSet();
            return outcome.Resolution == AbsentResolution.Prune
                ? baseline.Where(b => !affected.Contains((b.Ecosystem, b.Identifier))).ToList()
                : baseline.Select(b => affected.Contains((b.Ecosystem, b.Identifier)) ? b with { IsTracked = false } : b).ToList();
        }
    }
}
