using System.Globalization;
using System.Text.RegularExpressions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// The migration guides that release notes link to. Only the stable <c>X.0.*</c> releases of a major are read: an
/// earlier minor may link the next major's guide, and a prerelease a page that is gone by the release.
/// </summary>
public static partial class LinkedMigrationGuides
{
    private static readonly string[] GitHubChangePages =
        ["pull", "pulls", "issues", "commit", "commits", "compare", "discussions"];

    private const string Label = @"(?<label>[^\[\]\r\n]{1,200})";

    /// <summary>
    /// An address whose parentheses are balanced, so the one that closes a Markdown link is left out. Read to just
    /// past <see cref="VersionBounds.MaxReleaseNotesUrlLength"/> (2048), so a longer one is dropped, not cut.
    /// </summary>
    private const string Address = @"https://(?:[^\s()<>\[\]""'`]|\([^\s()<>\[\]""'`]{0,2049}\)){1,2049}";

    /// <summary>As <see cref="Address"/>, up to a table's <c>|</c>.</summary>
    private const string BareAddress = @"https://(?:[^\s()<>\[\]""'`|]|\([^\s()<>\[\]""'`|]{0,2049}\)){1,2049}";

    /// <summary>Bounded, as an address may be one long run of digits and dots.</summary>
    private const string Version = @"[0-9]{1,3}(?:\.[0-9x]{1,5}){0,3}";

    private const string ImageAddress = @"\((?:[^()\r\n]|\([^()\r\n]{0,2049}\)){0,2049}\)";

    /// <summary>The guide linked for each of <paramref name="majors"/> that has one.</summary>
    public static IReadOnlyList<MigrationGuide> Of(IEnumerable<int> majors, IReadOnlyList<VersionDelta> versions)
    {
        ArgumentNullException.ThrowIfNull(majors);
        ArgumentNullException.ThrowIfNull(versions);
        var notes = versions.ToLookup(v => MajorReleased(v.VersionString), v => v.Enrichments.RankedNotes());
        return
        [
            .. majors
                .Select(major => (Major: major, Url: BestLink(major, notes[major].SelectMany(n => n).Select(n => n.Text))))
                .Where(guide => guide.Url is not null)
                .Select(guide => new MigrationGuide(guide.Major, guide.Url!)),
        ];
    }

    private static int? MajorReleased(string version) =>
        MajorReleaseRegex().Match(version) is { Success: true } match ? Number(match) : null;

    private static string? BestLink(int major, IEnumerable<string> notes) =>
        notes
            .SelectMany(text => LinkRegex().Matches(text))
            .Select(match => Link.Read(match.Groups["label"].Value, AddressOf(match)))
            .OfType<Link>()
            .Where(link => link.Majors.Count == 0 || link.Majors.Contains(major))
            .OrderByDescending(link => link.Majors.Count > 0)
            .ThenByDescending(link => link.Label.Contains("guide", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault()?.Url;

    /// <summary>The address, without its sentence's punctuation when it stands on its own; empty for an image.</summary>
    private static string AddressOf(Match link) =>
        link.Groups["bare"].Success
            ? link.Value.TrimEnd('.', ',', ';', ':', '!', '?', '*', '_')
            : link.Groups["url"].Value;

    private static int Number(Match match) =>
        int.Parse(match.Groups["major"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>A link to a guide, and the majors its label and address name.</summary>
    private sealed record Link(string Label, string Url, IReadOnlyList<int> Majors)
    {
        public static Link? Read(string label, string address)
        {
            var url = VersionEnrichment.Linkable(address);
            if (url.Length == 0 || PageOf(new Uri(url)) is not { } page)
            {
                return null;
            }

            var text = $"{label} {page}";
            return KeywordRegex().IsMatch(text)
                ? new Link(label, url, [.. NumberRegex().Matches(text).Where(m => m.Groups["major"].Success).Select(Number)])
                : null;
        }

        /// <summary>
        /// The address without its host and GitHub repository, whose names say nothing about the page
        /// (<c>fluentmigrator/fluentmigrator</c>), or null for a GitHub page that shows a change.
        /// </summary>
        private static string? PageOf(Uri url)
        {
            var page = Uri.UnescapeDataString(url.PathAndQuery + url.Fragment);
            if (url.Host is not ("github.com" or "www.github.com"))
            {
                return page;
            }

            var segments = page.Split('/');
            return segments.Length > 3 && !GitHubChangePages.Contains(segments[3], StringComparer.OrdinalIgnoreCase)
                ? string.Join('/', segments[3..])
                : null;
        }
    }

    [GeneratedRegex(@"^v?(?<major>[0-9]{1,3})\.0(?:\.[0-9]+)*(?:\+.*)?$", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MajorReleaseRegex();

    /// <summary>
    /// A Markdown link, whose label may be a badge's text, or an address on its own. An image is matched without an
    /// address, so its file is not read as a link.
    /// </summary>
    [GeneratedRegex(
        $@"\[(?:!\[{Label}\]{ImageAddress}|{Label})\]\(\s*<?(?<url>{Address})"
        + $@"|!\[[^\[\]\r\n]{{0,200}}\]{ImageAddress}"
        + $"|(?<bare>{BareAddress})",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkRegex();

    /// <summary>Not <c>migrations</c>, which are a database's.</summary>
    [GeneratedRegex(@"migrat(?!ions\b)|upgrad", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeywordRegex();

    /// <summary>
    /// The major of each version a guide leads to. A date, a commit hash and the versions after <c>from</c> are
    /// matched without one, and the first version of <c>4-to-5</c> is passed over.
    /// </summary>
    [GeneratedRegex(
        "[0-9]{4}[-/][0-9]{1,2}(?:[-/][0-9]{1,2})?"
        + @"|\b[0-9a-f]{40}\b"
        + $@"|(?<![a-z])from[\s_-]+(?:(?!to\b)[a-z]+[\s_-]+){{0,2}}?v?{Version}(?:[\s_-]+(?:or|and)[\s_-]+v?{Version}){{0,3}}"
        + $@"|(?<![0-9.])(?!{Version}[\s_-]+to[\s_-])(?<major>[0-9]{{1,3}})(?![0-9a-z])",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberRegex();
}
