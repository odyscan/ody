namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>Builds a <see cref="TrackingReview"/> by merging a new discovery with the stored baseline.</summary>
/// <remarks>
/// Identity is the exact, case-sensitive <c>(ecosystem, identifier)</c>, so the caller first gives discovered
/// packages their stored spelling. "Updated" means the resolved version changed. A new integration starts tracked;
/// an existing one keeps its value.
/// </remarks>
public static class TrackingReviewBuilder
{
    /// <summary>
    /// Merges <paramref name="discovered"/> with <paramref name="baseline"/>. Baseline integrations not
    /// discovered become removed rows.
    /// </summary>
    public static TrackingReview Build(
        IReadOnlyList<ConsolidatedIntegration> discovered,
        IReadOnlyList<PersistedIntegration> baseline)
    {
        ArgumentNullException.ThrowIfNull(discovered);
        ArgumentNullException.ThrowIfNull(baseline);

        var baselineByKey = IndexLastWins(baseline);
        var discoveredKeys = new HashSet<(string, string)>();
        var rows = new List<ReviewRow>(discovered.Count + baseline.Count);

        foreach (var integration in discovered)
        {
            var key = (integration.Ecosystem, integration.Identifier);
            discoveredKeys.Add(key);

            var manifests = ManifestsOf(integration);
            var frozen = integration.Occurrences.Select(o => o.IsFrozen).ToFrozenState();

            if (baselineByKey.TryGetValue(key, out var prior))
            {
                var state = string.Equals(prior.ResolvedVersion, integration.ResolvedVersion, StringComparison.Ordinal)
                    ? ReviewState.Unchanged
                    : ReviewState.Updated;
                rows.Add(new ReviewRow(
                    integration.Ecosystem, integration.Identifier, integration.ResolvedVersion,
                    prior.IsTracked, frozen, manifests, state,
                    integration.Occurrences, integration.Metadata, prior.Scope));
            }
            else
            {
                rows.Add(new ReviewRow(
                    integration.Ecosystem, integration.Identifier, integration.ResolvedVersion,
                    IsTracked: true, frozen, manifests, ReviewState.New,
                    integration.Occurrences, integration.Metadata));
            }
        }

        foreach (var prior in baseline)
        {
            if (discoveredKeys.Contains((prior.Ecosystem, prior.Identifier)))
                continue;

            rows.Add(new ReviewRow(
                prior.Ecosystem, prior.Identifier, prior.ResolvedVersion,
                prior.IsTracked, prior.FrozenState, prior.Manifests, ReviewState.Removed,
                prior.Occurrences, prior.Metadata, prior.Scope));
        }

        return FromRows(rows);
    }

    /// <summary>
    /// A review of the baseline alone, for the manage view with no discovery walk. Every row is
    /// <see cref="ReviewState.Unchanged"/>.
    /// </summary>
    public static TrackingReview BuildFromPersisted(IReadOnlyList<PersistedIntegration> baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);

        var rows = baseline.Select(p => new ReviewRow(
            p.Ecosystem, p.Identifier, p.ResolvedVersion,
            p.IsTracked, p.FrozenState, p.Manifests, ReviewState.Unchanged,
            p.Occurrences, p.Metadata, p.Scope));

        return FromRows(rows);
    }

    private static Dictionary<(string, string), PersistedIntegration> IndexLastWins(
        IReadOnlyList<PersistedIntegration> baseline)
    {
        var byKey = new Dictionary<(string, string), PersistedIntegration>();
        foreach (var prior in baseline)
            byKey[(prior.Ecosystem, prior.Identifier)] = prior;

        return byKey;
    }

    private static IReadOnlyList<string> ManifestsOf(ConsolidatedIntegration integration) =>
        integration.Occurrences.Select(o => o.ManifestPath).DistinctOrdered();

    private static TrackingReview FromRows(IEnumerable<ReviewRow> rows)
    {
        var groups = rows
            .GroupBy(r => r.Ecosystem, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new EcosystemGroup(
                g.Key,
                g.OrderBy(r => r.Identifier, StringComparer.Ordinal).ToList()))
            .ToList();

        return new TrackingReview(groups);
    }
}
