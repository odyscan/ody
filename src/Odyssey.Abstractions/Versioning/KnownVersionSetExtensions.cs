namespace Odyssey.Abstractions.Versioning;

/// <summary>
/// The backport rule, kept here so the scanner that records backports and a detector that fetches more for
/// them pick the same versions.
/// </summary>
public static class KnownVersionSetExtensions
{
    /// <summary>
    /// Every backport costs an enrichment, and a known set can have gaps that are not real backports.
    /// </summary>
    public const int BackportLimit = 10;

    extension(IReadOnlyCollection<string> held)
    {
        /// <summary>
        /// The <paramref name="candidates"/> not held but above the lowest held version, oldest first: at most
        /// <see cref="BackportLimit"/>, the highest kept, and how many were left for later scans. Anything below
        /// every held version predates the first scan. A prerelease counts only with
        /// <paramref name="includePrerelease"/>.
        /// </summary>
        public (IReadOnlyList<string> Backports, int Deferred) BackportsAmong(
            IEnumerable<string> candidates, bool includePrerelease)
        {
            var heldSpellings = held.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var unheld = VersionNormalizer.Between(
                candidates.Where(c => !heldSpellings.Contains(c) && (includePrerelease || !VersionNormalizer.IsPrerelease(c))),
                c => c,
                after: VersionNormalizer.Oldest(held));
            var backports = VersionNormalizer.Sort(unheld).TakeLast(BackportLimit).ToList();

            return (backports, unheld.Count - backports.Count);
        }
    }
}
