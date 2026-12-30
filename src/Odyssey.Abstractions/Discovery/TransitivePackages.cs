namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Finds the <see cref="TransitivePackage"/>s: every version the lock files resolve, less the ones the
/// integrations resolve to.
/// </summary>
public static class TransitivePackages
{
    /// <summary>
    /// Compares <c>(ecosystem, identifier, version)</c>: identifiers with the ecosystem's
    /// <paramref name="identifierComparer"/>, the rest ignoring case.
    /// </summary>
    public static IEqualityComparer<(string Ecosystem, string Identifier, string Version)> KeyComparer(
        Func<string, StringComparer> identifierComparer) => new PackageVersionComparer(identifierComparer);

    /// <summary>The resolved versions no integration covers, ordered by ecosystem, identifier and version.</summary>
    internal static IReadOnlyList<TransitivePackage> Of(
        IReadOnlyList<ConsolidatedIntegration> integrations,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        StringComparer identifierComparer)
    {
        ArgumentNullException.ThrowIfNull(integrations);
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(identifierComparer);

        var keyComparer = KeyComparer(_ => identifierComparer);
        var covered = integrations
            .Where(i => !string.IsNullOrEmpty(i.ResolvedVersion))
            .Select(i => (i.Ecosystem, i.Identifier, i.ResolvedVersion!))
            .ToHashSet(keyComparer);

        return snapshots
            .Where(s => !string.IsNullOrEmpty(s.Identifier) && !string.IsNullOrEmpty(s.Version))
            .GroupBy(s => (s.Ecosystem, s.Identifier, s.Version!), keyComparer)
            .Where(pair => !covered.Contains(pair.Key))
            .Select(pair => new TransitivePackage(
                pair.First().Ecosystem,
                pair.First().Identifier,
                pair.First().Version!,
                [.. pair.Select(s => s.SourceFilePath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]))
            .OrderBy(p => p.Ecosystem, StringComparer.Ordinal)
            .ThenBy(p => p.Identifier, StringComparer.Ordinal)
            .ThenBy(p => p.Version, StringComparer.Ordinal)
            .ToList();
    }

    private sealed class PackageVersionComparer(Func<string, StringComparer> identifierComparer)
        : IEqualityComparer<(string Ecosystem, string Identifier, string Version)>
    {
        private static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;

        public bool Equals((string Ecosystem, string Identifier, string Version) x, (string Ecosystem, string Identifier, string Version) y) =>
            Ignore.Equals(x.Ecosystem, y.Ecosystem)
            && identifierComparer(x.Ecosystem).Equals(x.Identifier, y.Identifier)
            && Ignore.Equals(x.Version, y.Version);

        public int GetHashCode((string Ecosystem, string Identifier, string Version) key) =>
            HashCode.Combine(
                Ignore.GetHashCode(key.Ecosystem),
                identifierComparer(key.Ecosystem).GetHashCode(key.Identifier),
                Ignore.GetHashCode(key.Version));
    }
}
