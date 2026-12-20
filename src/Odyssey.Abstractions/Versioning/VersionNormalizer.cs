using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Versioning;

/// <summary>
/// Orders version strings of every shape: semantic versions, NuGet's four-part versions, prefixed tags such
/// as <c>v1.0.0</c>, and dash dates such as <c>2024-01-15</c>, read as 2024.1.15. Strings no parser reads
/// sort by text, below every parsed version. The original strings are kept.
/// </summary>
public static partial class VersionNormalizer
{
    private const int LexicographicTier = 0;
    private const int ParsedTier = 1;

    private readonly record struct VersionRank(int Tier, string Key);

    /// <summary>Negative when <paramref name="version1"/> is older, positive when newer, zero when equal.</summary>
    /// <remarks>
    /// Blank and unparseable strings rank below every real version. Build metadata is ignored, so
    /// <c>1.0.0</c> equals <c>1.0.0+build</c>.
    /// </remarks>
    public static int Compare(string? version1, string? version2) =>
        CompareRanks(Classify(version1), Classify(version2));

    /// <summary>
    /// Whether <paramref name="version1"/> is newer than <paramref name="version2"/>. False when either is
    /// blank.
    /// </summary>
    public static bool IsNewerThan(string? version1, string? version2) =>
        !string.IsNullOrWhiteSpace(version1) &&
        !string.IsNullOrWhiteSpace(version2) &&
        Compare(version1, version2) > 0;

    /// <summary>
    /// Whether <paramref name="version"/> has a prerelease label. False for anything no parser reads. Trust
    /// this over a registry's flag, which a stored bag may lack.
    /// </summary>
    public static bool IsPrerelease(string? version) =>
        !string.IsNullOrWhiteSpace(version)
        && TryParseVersion(version, out var parsed)
        && parsed.Version.IsPrerelease;

    /// <summary>Whether a report shows <paramref name="version"/>: a prerelease only when its project tracks them.</summary>
    public static bool IsReported(string? version, bool tracksPrerelease) =>
        tracksPrerelease || !IsPrerelease(version);

    /// <summary>
    /// The items whose version is newer than <paramref name="baseline"/>, or all of them when it is blank.
    /// Prefer it to filtering on <see cref="IsNewerThan"/>, which parses the baseline once per item.
    /// </summary>
    public static IReadOnlyList<T> NewerThan<T>(
        IEnumerable<T> items, Func<T, string> versionSelector, string? baseline)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(versionSelector);

        if (string.IsNullOrWhiteSpace(baseline))
        {
            return [.. items];
        }

        var baselineRank = Classify(baseline);
        var keptItems = new List<T>();
        var rejectedAsUnparseable = 0;

        foreach (var item in items)
        {
            var rank = Classify(versionSelector(item));
            if (rank is null)
            {
                continue;
            }

            if (CompareRanks(rank, baselineRank) > 0)
            {
                keptItems.Add(item);
            }
            else if (IsHeldBackByTier(rank.Value, baselineRank))
            {
                rejectedAsUnparseable++;
            }
        }

        if (rejectedAsUnparseable > 0)
        {
            OdysseyMetrics.VersionsRejectedAsUnparseable.Add(rejectedAsUnparseable);
        }

        return keptItems;
    }

    private static bool IsHeldBackByTier(VersionRank rank, VersionRank? baseline) =>
        baseline is { } parsedBaseline && rank.Tier < parsedBaseline.Tier;

    /// <summary>
    /// Whether a parser read <paramref name="version"/>. False for a blank, a floating specifier or a tag.
    /// </summary>
    public static bool IsParsed(string? version) => Classify(version)?.Tier == ParsedTier;

    /// <summary>
    /// The items newer than <paramref name="after"/> and not newer than <paramref name="upTo"/>, in their
    /// original order. Nothing is newer than a blank <paramref name="after"/>.
    /// </summary>
    /// <remarks>Unlike <see cref="NewerThan{T}"/>, it records no metric.</remarks>
    public static IReadOnlyList<T> Between<T>(
        IEnumerable<T> items, Func<T, string> versionSelector, string? after, string? upTo = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(versionSelector);

        if (Classify(after) is not { } afterRank)
        {
            return [];
        }

        var upToRank = Classify(upTo);

        return
        [
            .. items.Where(item =>
                Classify(versionSelector(item)) is { } rank
                && CompareRanks(rank, afterRank) > 0
                && (upToRank is null || CompareRanks(rank, upToRank) <= 0))
        ];
    }

    /// <summary>
    /// The newest version, or <see langword="null"/> when none is usable. Ties, such as <c>1.0.0</c> and
    /// <c>1.0.0+build.2</c>, break on the original text, so input order does not matter.
    /// </summary>
    public static string? Newest(IEnumerable<string?> versions) => Extreme(versions, preferGreater: true);

    /// <summary>The oldest version, or <see langword="null"/> when none is usable.</summary>
    /// <remarks>
    /// Not the minimum under <see cref="Compare"/>: an unparseable string such as <c>lts/*</c> is never the
    /// oldest while a parsed version is present. Ties break as in <see cref="Newest"/>.
    /// </remarks>
    public static string? Oldest(IEnumerable<string?> versions) => Extreme(versions, preferGreater: false);

    /// <summary>
    /// Sorts versions oldest first. Unparseable ones come first, and ties break on the original text.
    /// </summary>
    public static IReadOnlyList<string> Sort(IEnumerable<string> versions) => SortBy(versions, v => v);

    /// <summary>Sorts <paramref name="items"/> by their version, as <see cref="Sort"/> does.</summary>
    public static IReadOnlyList<T> SortBy<T>(IEnumerable<T> items, Func<T, string> versionSelector)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(versionSelector);

        return
        [
            .. items
                .Select(item => (Item: item, Version: versionSelector(item)))
                .OrderBy(pair => (Rank: Classify(pair.Version), pair.Version), RankedVersionComparer)
                .Select(pair => pair.Item)
        ];
    }

    private static readonly IComparer<(VersionRank? Rank, string Version)> RankedVersionComparer =
        Comparer<(VersionRank? Rank, string Version)>.Create(static (x, y) =>
            CompareRanks(x.Rank, y.Rank) is var precedence && precedence != 0
                ? precedence
                : string.CompareOrdinal(x.Version, y.Version));

    private static int CompareRanks(VersionRank? first, VersionRank? second)
    {
        if (first is not { } a)
        {
            return second is null ? 0 : -1;
        }

        if (second is not { } b)
        {
            return 1;
        }

        return a.Tier != b.Tier
            ? a.Tier.CompareTo(b.Tier)
            : string.CompareOrdinal(a.Key, b.Key);
    }

    private static string? Extreme(IEnumerable<string?> versions, bool preferGreater)
    {
        ArgumentNullException.ThrowIfNull(versions);

        string? best = null;
        VersionRank bestRank = default;

        foreach (var candidate in versions)
        {
            if (candidate is null || Classify(candidate) is not { } rank)
            {
                continue;
            }

            if (best is null || IsBetter(rank, candidate, bestRank, best, preferGreater))
            {
                best = candidate;
                bestRank = rank;
            }
        }

        return best;

        static bool IsBetter(
            VersionRank candidate, string candidateVersion,
            VersionRank incumbent, string incumbentVersion,
            bool preferGreater)
        {
            if (candidate.Tier != incumbent.Tier)
            {
                return candidate.Tier > incumbent.Tier;
            }

            var comparison = string.CompareOrdinal(candidate.Key, incumbent.Key);
            if (comparison == 0)
            {
                comparison = string.CompareOrdinal(candidateVersion, incumbentVersion);
            }

            return preferGreater ? comparison > 0 : comparison < 0;
        }
    }
}
