using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Discovery;

/// <summary>Collapses per-file results into one tracked integration per <c>(ecosystem, identifier)</c>.</summary>
/// <remarks>
/// Lock files only supply versions, so their transitive entries are never tracked. The resolved version
/// is <c>exactVersion ?? lockVersion ?? floor ?? null</c>; a range with no lock file waits for a scan.
/// </remarks>
internal static class OccurrenceConsolidator
{
    /// <summary>
    /// One integration per declared <c>(ecosystem, identifier)</c>, ordered by ecosystem then identifier.
    /// </summary>
    /// <param name="declarations">Integrations from declaration manifests, which are tracked.</param>
    /// <param name="snapshots">Integrations from lock files, which only supply versions.</param>
    /// <param name="identifierComparer">Decides which spellings name one package; the first one found is kept.</param>
    public static IReadOnlyList<ConsolidatedIntegration> Consolidate(
        IReadOnlyList<DiscoveredIntegration> declarations,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        StringComparer identifierComparer)
    {
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(identifierComparer);

        var keyComparer = KeyComparer(identifierComparer);
        var lockVersions = BuildVersionMap(snapshots, keyComparer);
        var lockFiles = snapshots.ToLookup(s => (s.Ecosystem, s.Identifier), s => s.SourceFilePath, keyComparer);

        return declarations
            .GroupBy(d => (d.Ecosystem, d.Identifier), keyComparer)
            .Select(group => BuildIntegration(group.Key.Ecosystem, group.Key.Identifier, group, lockVersions) with
            {
                LockFiles = [.. lockFiles[group.Key].Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            })
            .OrderBy(i => i.Ecosystem, StringComparer.Ordinal)
            .ThenBy(i => i.Identifier, StringComparer.Ordinal)
            .ToList();
    }

    private static EqualityComparer<(string Ecosystem, string Identifier)> KeyComparer(StringComparer identifierComparer) =>
        EqualityComparer<(string Ecosystem, string Identifier)>.Create(
            (x, y) => x.Ecosystem == y.Ecosystem && identifierComparer.Equals(x.Identifier, y.Identifier),
            key => HashCode.Combine(key.Ecosystem, identifierComparer.GetHashCode(key.Identifier)));

    private static Dictionary<(string Ecosystem, string Identifier), string> BuildVersionMap(
        IReadOnlyList<DiscoveredIntegration> snapshots,
        IEqualityComparer<(string Ecosystem, string Identifier)> keyComparer)
    {
        var map = new Dictionary<(string Ecosystem, string Identifier), string>(keyComparer);
        foreach (var snapshot in snapshots)
        {
            if (string.IsNullOrEmpty(snapshot.Version))
                continue;

            map.TryAdd((snapshot.Ecosystem, snapshot.Identifier), snapshot.Version);
        }
        return map;
    }

    private static ConsolidatedIntegration BuildIntegration(
        string ecosystem,
        string identifier,
        IEnumerable<DiscoveredIntegration> group,
        IReadOnlyDictionary<(string Ecosystem, string Identifier), string> lockVersions)
    {
        var occurrences = DistinctOccurrences(group)
            .Select(ToOccurrence)
            .OrderBy(o => o.ManifestPath, StringComparer.Ordinal)
            .ToList();

        var exactVersion = occurrences.FirstOrDefault(o => o.IsFrozen && o.ResolvedVersion is not null)?.ResolvedVersion;
        var floor = occurrences.FirstOrDefault(o => !o.IsFrozen && o.ResolvedVersion is not null)?.ResolvedVersion;
        lockVersions.TryGetValue((ecosystem, identifier), out var lockVersion);

        var resolved = exactVersion ?? lockVersion ?? floor;

        return new ConsolidatedIntegration(ecosystem, identifier, resolved, occurrences);
    }

    private static IEnumerable<DiscoveredIntegration> DistinctOccurrences(IEnumerable<DiscoveredIntegration> group) =>
        group.DistinctBy(d => (d.SourceFilePath, d.Constraint, d.Version, d.IsFrozen));

    private static IntegrationOccurrence ToOccurrence(DiscoveredIntegration declaration) => new(
        declaration.SourceFilePath,
        declaration.Constraint,
        declaration.Version,
        declaration.IsFrozen,
        (JsonObject?)declaration.Metadata?.DeepClone());
}
