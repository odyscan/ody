using System.Text.RegularExpressions;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// A changelog's lines, and the ones that open a release, read once per file. Releases are either all headed or all
/// bare, by the majority of the file's release lines, so one stray heading does not decide it.
/// </summary>
internal sealed partial class ChangelogText
{
    private readonly string[] _lines;
    private readonly List<Release> _releases;
    private List<string>? _namedVersions;

    public ChangelogText(string content)
    {
        _lines = content.Split('\n');
        Length = content.Length;
        _releases = ReleasesOf(_lines);
    }

    private readonly record struct Release(int Line, ChangelogHeading Heading);

    public int Length { get; }

    public int LineCount => _lines.Length;

    /// <summary>
    /// The version's section with its heading, or null. The heading that spells the version exactly wins, then the
    /// first that spells it with other trailing zeros, then the first that names it in a list or a range.
    /// </summary>
    public string? SectionOf(string version)
    {
        var index = _releases.FindIndex(r => r.Heading.Version.AsSpan().Spells(version, padded: false));
        if (index < 0)
            index = _releases.FindIndex(r => r.Heading.Spells(version));
        if (index < 0)
            index = _releases.FindIndex(r => r.Heading.AlsoNames(version));
        if (index < 0)
            return null;

        var (start, heading) = _releases[index];
        var next = _releases.FindIndex(index + 1, r => !heading.NestsPrerelease(r.Heading));
        var end = next < 0 ? _lines.Length : _releases[next].Line;
        var body = string.Join('\n', _lines[(start + 1)..end]).Trim();
        return body.Length == 0 ? _lines[start].Trim() : $"{_lines[start].Trim()}\n{body}";
    }

    /// <summary>
    /// True when the file names other versions but not this one, such as a release older than the file.
    /// Otherwise the file has the version and we failed to read it.
    /// </summary>
    public bool LacksOnly(string version)
    {
        var named = NamedVersions;
        return named.Count > 0 && !named.Exists(v => v.AsSpan().Spells(version, padded: true));
    }

    /// <summary>
    /// Whether <paramref name="version"/> is older than every version the file names: its section was dropped from
    /// the file. Any other miss would repeat at the tag. A version that does not parse ranks below every other, so it
    /// is never older.
    /// </summary>
    public bool StartsAfter(string version)
    {
        if (!VersionNormalizer.IsParsed(version))
            return false;

        var named = NamedVersions;
        return named.Count > 0 && named.TrueForAll(v => VersionNormalizer.Compare(version, v) < 0);
    }

    /// <summary>
    /// Every version a line names, whatever the file's style. Looser than a release on purpose: a heading that opens
    /// none (<c>## Support for Xcode 16.0</c>) still names its version here.
    /// </summary>
    private List<string> NamedVersions => _namedVersions ??= [.. _lines.Select(NamedVersion).Where(v => v.Length > 0)];

    private static string NamedVersion(string line) =>
        ChangelogHeading.Read(line) is { IsWorded: false } release
            ? release.Version
            : LooseHeadingRegex().Match(ChangelogHeading.Truncate(line)).Groups["version"].Value;

    private static List<Release> ReleasesOf(string[] lines)
    {
        var candidates = Candidates(lines);
        var headed = HeadedReleases([.. candidates.Where(c => c.Heading.IsHeaded)]);
        var bare = candidates.FindAll(c => !c.Heading.IsHeaded);
        return headed.Count >= bare.Count ? headed : bare;
    }

    /// <summary>
    /// Every line outside a code block that may open a release. When a block in the file never closes, a heading may
    /// only look like it is in one: then <c># 1.2.3</c> is still a shell comment, but a deeper heading ends the block.
    /// </summary>
    private static List<Release> Candidates(string[] lines)
    {
        var everyBlockCloses = lines.Aggregate((MarkdownFence?)null, MarkdownFence.After) is null;
        var candidates = new List<Release>();
        MarkdownFence? openBlock = null;
        for (var i = 0; i < lines.Length; i++)
        {
            openBlock = MarkdownFence.After(openBlock, lines[i]);
            if (openBlock is not null && everyBlockCloses)
                continue;

            if (ChangelogHeading.Read(lines[i]) is not { } heading || (openBlock is not null && heading.Level == 1))
                continue;

            candidates.Add(new Release(i, heading));
            if (heading.Level > 1)
                openBlock = null;
        }

        return candidates;
    }

    /// <summary>
    /// The headings that open a release. One with words before its version does when the same words head another
    /// version too. A heading deeper than most releases is part of a release's notes ("### Node.js 18.0"), unless it
    /// reads as a full release or its words also head releases at the usual level.
    /// </summary>
    private static List<Release> HeadedReleases(List<Release> headings)
    {
        var repeated = Wordings(headings
            .Where(h => h.Heading.IsWorded)
            .GroupBy(h => h.Heading.Wording, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.DistinctBy(h => h.Heading.Version).Skip(1).Any())
            .Select(g => g.First()));

        var releases = headings.FindAll(h => !h.Heading.IsWorded || repeated.Contains(h.Heading.Wording));
        var usualLevel = UsualLevel(releases);
        var usualWordings = Wordings(releases.Where(h => h.Heading.Level <= usualLevel));

        return releases.FindAll(h => h.Heading.Level <= usualLevel
            || (h.Heading.IsWorded ? usualWordings.Contains(h.Heading.Wording) : h.Heading.IsFullRelease));
    }

    /// <summary>
    /// The level most releases are at, the higher one on a tie. Headings without words decide it; a single one may be
    /// the file's title, so then all do.
    /// </summary>
    private static int UsualLevel(List<Release> releases)
    {
        var plain = releases.FindAll(h => !h.Heading.IsWorded);
        return (plain.Count > 1 ? plain : releases)
            .CountBy(h => h.Heading.Level)
            .OrderByDescending(level => level.Value)
            .ThenBy(level => level.Key)
            .FirstOrDefault().Key;
    }

    private static HashSet<string> Wordings(IEnumerable<Release> releases) =>
        releases.Select(r => r.Heading.Wording).ToHashSet(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(
        @"^#{2,3}\s.*?\[?v?(?<version>\d+\.\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.-]+)?)\]?",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex LooseHeadingRegex();
}
