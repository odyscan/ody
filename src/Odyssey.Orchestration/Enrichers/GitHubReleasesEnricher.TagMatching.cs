using System.Text.RegularExpressions;
using Odyssey.Orchestration.ReleasePages;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubReleasesEnricher
{
    /// <summary>
    /// What may stand between a tag's prefix and its version: <c>pkg@1.0.0</c>, <c>Pkg_1.0.0</c>, <c>pkg-1.0.0</c>,
    /// <c>rel/1.0.0</c>.
    /// </summary>
    private const string TagSeparators = "@_-/";

    /// <summary>Invisible characters that <see cref="char.IsWhiteSpace(char)"/> does not count as whitespace.</summary>
    private const string ZeroWidthChars = "​‌‍﻿";

    /// <summary>
    /// How far a release may be dated from its registry publish: for a tag that drops the first number, and for a
    /// version that may be older than the page. three.js's <c>r186</c> came 16 days after.
    /// </summary>
    private static readonly TimeSpan ReleaseDateWindow = TimeSpan.FromDays(30);

    /// <summary>A version-like tag. Its class repeats <see cref="TagSeparators"/>: a generated regex can't read one.</summary>
    [GeneratedRegex(@"^[vV]?\d|[@_/-][vV]?\d+\.\d")]
    private static partial Regex VersionTagRegex();

    /// <summary>The package's own release on the page, or else its part of a release it shares.</summary>
    private static GitHubRelease? MatchByName(ReleaseList releases, string version, string[] packageNames) =>
        MatchByPrefix(releases, version, packageNames)?.NamedByItsTag() ?? MatchPart(releases.Parts, version, packageNames);

    /// <summary>The first release among <paramref name="parts"/> that names the package and version, as its notes.</summary>
    private static GitHubRelease? MatchPart(ReleasePart[] parts, string version, string[] packageNames) =>
        packageNames
            .Select(name => Array.FindAll(parts, part => part.Entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            .Select(named => ExactThenPadded(padded => PartsFor(named, version, padded)))
            .FirstOrDefault(found => found is not null) is { } found
                ? NotesFrom(found, parts, version)
                : null;

    /// <summary>
    /// The first release's parts for the version, or null. A prerelease may already name the stable version it leads
    /// to, so it only gives notes to a prerelease.
    /// </summary>
    private static ReleasePart[]? PartsFor(ReleasePart[] named, string version, bool padded)
    {
        var found = Array.FindAll(named, part =>
            part.Entry.Version.AsSpan().Spells(version, padded) && (!part.Release.Prerelease || version.Contains('-')));
        return found is [var first, ..] ? Array.FindAll(found, part => part.IsIn(first.Release)) : null;
    }

    /// <summary>
    /// The release of <paramref name="found"/> narrowed to those parts, or null when they only say where to look. It
    /// stays whole when it has the version's own tag and names no other package: all of it is about this one.
    /// </summary>
    private static GitHubRelease? NotesFrom(ReleasePart[] found, ReleasePart[] parts, string version)
    {
        var (release, entry) = found[0];
        if (IsTagOf(release.TagName, version)
            && Array.TrueForAll(parts, part => !part.IsIn(release) || part.Entry.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return release;
        }

        var narrowed = release.NarrowedTo([.. found.Select(part => part.Entry)]);
        return ReleasePageLink.SaysMoreThanWhereToLook(narrowed.Body) ? narrowed : null;
    }

    /// <summary>Whether the tag spells the version, bare or after any prefix.</summary>
    private static bool IsTagOf(string tag, string version) =>
        tag.TrimVersionPrefix().Spells(version, padded: true) || SpelledPrefixLength(tag, version, padded: true) > 0;

    private static ReleasePart[] PartsOf(IEnumerable<GitHubRelease> releases) =>
        [.. releases.SelectMany(release => ReleaseEntry.In(release.Body), (release, entry) => new ReleasePart(release, entry))];

    /// <summary>A tag on the page whose prefix names the package.</summary>
    private static GitHubRelease? MatchByPrefix(ReleaseList releases, string version, string[] packageNames) =>
        ExactThenPadded(padded => Array.Find(releases.Published, release =>
            SpelledPrefixLength(release.TagName, version, padded) is > 0 and var length
            && packageNames.Any(name =>
                name.Length == length && release.TagName.StartsWith(name, StringComparison.OrdinalIgnoreCase))));

    /// <summary>A bare tag on the page.</summary>
    private static GitHubRelease? MatchBare(ReleaseList releases, string version) =>
        ExactThenPadded(padded => Array.Find(releases.Published, release =>
            release.TagName.TrimVersionPrefix().Spells(version, padded)));

    /// <summary>
    /// The only tag on the page that spells the version after some other prefix. When there are exact
    /// spellings, those are the ones that must be alone.
    /// </summary>
    private static GitHubRelease? LoneSpelling(ReleaseList releases, string version) =>
        ExactThenPadded(padded =>
            Array.FindAll(releases.Published, release => SpelledPrefixLength(release.TagName, version, padded) > 0)
                is { Length: > 0 } spellings ? spellings : null)
            is [var lone] ? lone : null;

    /// <summary>
    /// A tag that names the version without its first number (<c>r186</c> for <c>0.186.0</c>, <c>v33.5</c>
    /// for <c>3.33.5</c>), released within <see cref="ReleaseDateWindow"/> of the registry publish so mixed
    /// tag styles do not match an unrelated release. Of several, the closest to the publish.
    /// </summary>
    private static GitHubRelease? MatchDroppedMajor(ReleaseList releases, string version, DateTime? releasedAt)
    {
        var numberCount = version.AsSpan().NumberCount();
        if (releasedAt is not { } publishedAt || numberCount < 2)
            return null;

        var withoutMajor = version[(version.IndexOf('.') + 1)..];
        return ExactThenPadded(padded => releases.Published
            .Where(release => DropsMajor(release.TagName, withoutMajor, numberCount, padded)
                && DistanceFrom(release, publishedAt) <= ReleaseDateWindow)
            .MinBy(release => DistanceFrom(release, publishedAt)));
    }

    /// <summary>
    /// Whether <paramref name="tag"/> spells <paramref name="withoutMajor"/> in fewer numbers than the version has.
    /// A tag with as many is another version's own tag: <c>v0.1.0</c> is not <c>0.0.1</c>.
    /// </summary>
    private static bool DropsMajor(string tag, string withoutMajor, int versionNumberCount, bool padded)
    {
        var spelled = WithoutTextPrefix(tag);
        return spelled.NumberCount() < versionNumberCount && spelled.Spells(withoutMajor, padded);
    }

    private static TimeSpan? DistanceFrom(GitHubRelease release, DateTime publishedAt) =>
        (release.PublishedAt?.UtcDateTime - publishedAt)?.Duration();

    private static ReadOnlySpan<char> WithoutTextPrefix(string tag) =>
        tag.AsSpan().IndexOfAnyInRange('0', '9') is >= 0 and var start ? tag.AsSpan(start) : [];

    /// <summary>What <paramref name="find"/> returns for exact spellings, or else for padded ones.</summary>
    private static T? ExactThenPadded<T>(Func<bool, T?> find) where T : class =>
        find(false) ?? find(true);

    /// <summary>
    /// The length of the prefix in a tag spelled <c>{prefix}{separator}[v]{version}</c>, at the first separator
    /// the version follows, or -1 when the tag is bare or spells another version. The separator is what stops
    /// <c>x11.0.0</c> spelling <c>1.0.0</c>.
    /// </summary>
    private static int SpelledPrefixLength(string tag, string version, bool padded)
    {
        for (var i = 1; i < tag.Length; i++)
        {
            if (VersionStart(tag, i) is > 0 and var start && tag.AsSpan(start).Spells(version, padded))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Where the version starts in a tag whose prefix is <paramref name="prefixLength"/> long: past a separator
    /// and an optional <c>v</c>. -1 when no separator follows the prefix.
    /// </summary>
    private static int VersionStart(string tag, int prefixLength)
    {
        if (prefixLength >= tag.Length || !TagSeparators.Contains(tag[prefixLength]))
            return -1;

        var start = prefixLength + 1;
        return start < tag.Length && tag[start] is 'v' or 'V' ? start + 1 : start;
    }

    /// <summary>
    /// The names a tag prefix may give the package: <c>Org.Sub.Pkg</c>, <c>Sub.Pkg</c>, <c>Pkg</c>, and for a
    /// scoped npm package both <c>@scope/pkg</c> and <c>pkg</c>.
    /// </summary>
    internal static string[] PackageNames(string? packageId)
    {
        if (string.IsNullOrEmpty(packageId))
            return [];

        var unscoped = packageId.StartsWith('@') ? packageId[(packageId.IndexOf('/') + 1)..] : packageId;
        var segments = unscoped.Split('.');
        string[] trailingNames = [.. Enumerable.Range(0, segments.Length)
            .Select(start => string.Join('.', segments[start..]))
            .Where(name => name.Length > 0)];
        return unscoped == packageId ? trailingNames : [packageId, .. trailingNames];
    }

    /// <summary>
    /// The text before the version in the newest tag whose prefix names the package (<c>Pkg-v</c> from
    /// <c>Pkg-v9.0.0</c>), so a version beyond the page is looked up in the package's own spelling.
    /// </summary>
    private static string? LearnedPrefix(ReleaseList releases, string[] packageNames)
    {
        foreach (var tag in releases.Published.Select(release => release.TagName))
        {
            foreach (var name in packageNames.Where(name => tag.StartsWith(name, StringComparison.OrdinalIgnoreCase)))
            {
                if (VersionStart(tag, name.Length) is > 0 and var start && start < tag.Length && char.IsAsciiDigit(tag[start]))
                    return tag[..start];
            }
        }

        return null;
    }

    /// <summary>
    /// The tags to look up for a version not on the page: under the package's prefix when the page showed
    /// one, then bare, then <c>v</c>-prefixed, exact before padded. Padded spellings use one prefix only,
    /// since each costs a request for a version that may have no release.
    /// </summary>
    private static IEnumerable<string> LookupTags(
        string version, string? learnedPrefix, GitHubRelease? bareOnPage, string bareConvention)
    {
        string[] bare = bareOnPage is null ? [version, $"v{version}"] : [];
        var paddings = version.Paddings().Select(padding => (learnedPrefix ?? bareConvention) + padding);

        return learnedPrefix is not null ? [learnedPrefix + version, .. paddings, .. bare]
            : bare.Length > 0 ? [.. bare, .. paddings]
            : [];
    }

    /// <summary>The prefix the page's bare tags carry: <c>v</c> when any of them does.</summary>
    private static string BareConvention(ReleaseList releases) =>
        releases.Published.Any(release => release.TagName is ['v' or 'V', >= '0' and <= '9', ..]) ? "v" : "";
}
