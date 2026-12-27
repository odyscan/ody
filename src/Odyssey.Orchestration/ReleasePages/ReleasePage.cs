using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.ReleasePages;

/// <summary>A web page with release notes, as Markdown: one release's article, or a list of versions.</summary>
internal sealed partial class ReleasePage
{
    /// <summary>Articles measured to find the main one. Each is read whole, so a page of nested ones must not add up.</summary>
    private const int MaxArticlesMeasured = 20;

    private readonly string[] _lines;
    private readonly List<Heading> _headings;
    private readonly string _title;
    private readonly string _path;

    private ReleasePage(Uri url, string title, string text)
    {
        _lines = text.Split('\n');
        _headings = [.. HeadingsOf(_lines)];
        _title = $"{title}\n{_headings.Find(heading => heading.Level == 1)?.Text}";
        _path = url.AbsolutePath;
    }

    /// <summary>Joined on demand: a cached page would otherwise hold its text twice.</summary>
    public string Text => string.Join('\n', _lines);

    public bool IsEmpty => _lines is [""];

    /// <summary>Two versions of one product. An article may have headings for "Node.js 22.0" and "Angular 19.0".</summary>
    public bool ListsVersions => _headings
        .Where(heading => heading.Version.Length > 0)
        .GroupBy(heading => heading.Product, StringComparer.OrdinalIgnoreCase)
        .Any(product => product.DistinctBy(heading => heading.Version).Skip(1).Any());

    public static ReleasePage Parse(Uri url, string html)
    {
        using var document = UntrustedHtml.Parse(html);
        return new ReleasePage(url, document.Title ?? string.Empty, MainPart(document) is { } main ? PageMarkdown.Of(main, url) : string.Empty);
    }

    private static IElement? MainPart(IHtmlDocument document) =>
        MainArticle(document)
        ?? document.QuerySelector("main")
        ?? document.QuerySelector("[role=main]")
        ?? document.Body;

    /// <summary>
    /// The longest article, or the innermost one inside it that holds most of its text: a site may wrap the post in an
    /// article that also holds its comments, each an article too.
    /// </summary>
    private static IElement? MainArticle(IHtmlDocument document)
    {
        var articles = document.QuerySelectorAll("article").Take(MaxArticlesMeasured)
            .Select(article => (Element: article, article.TextContent.Length))
            .ToList();
        if (articles.Count == 0)
            return null;

        var longest = articles.MaxBy(article => article.Length);
        return Enumerable.Reverse(articles)
            .Where(article => article.Length * 2 >= longest.Length && longest.Element.Contains(article.Element))
            .MinBy(article => article.Length)
            .Element;
    }

    /// <summary>The version's own section, or null when the page does not list versions or leaves this one out.</summary>
    public string? SectionOf(string version) =>
        ListsVersions ? SectionOf(version, heading => heading.Version) : null;

    /// <summary>
    /// The section for <paramref name="version"/> of one product of a page that lists several, by the product's whole
    /// name, or null when the page has none.
    /// </summary>
    public string? SectionOf(string version, string product) =>
        SectionOf(version, heading => heading.VersionOf(product));

    /// <summary>
    /// The version's section of the page's main product: the first one whose heading names none of
    /// <paramref name="otherProducts"/>.
    /// </summary>
    public string? MainSectionOf(string version, IReadOnlyList<string> otherProducts) =>
        ListsVersions
            ? SectionOf(version, heading => otherProducts.Contains(heading.Product, StringComparer.OrdinalIgnoreCase) ? string.Empty : heading.Version)
            : null;

    private string? SectionOf(string version, Func<Heading, string> versionOf)
    {
        var start = _headings.FindIndex(h => versionOf(h) is { Length: > 0 } named && named.Spells(version, padded: false));
        if (start < 0)
            start = _headings.FindIndex(h => versionOf(h) is { Length: > 0 } named && named.Spells(version, padded: true));
        if (start < 0)
            return null;

        var heading = _headings[start];
        var end = _headings.Skip(start + 1).FirstOrDefault(next => next.Level <= heading.Level)?.Line ?? _lines.Length;
        return string.Join('\n', _lines[heading.Line..end]).Trim();
    }

    /// <summary>
    /// Whether the whole page is about <paramref name="version"/>: it lists no versions, and its title or address names
    /// the version's first two numbers. So a link that now leads to a home page gives nothing.
    /// </summary>
    public bool IsArticleAbout(string version)
    {
        if (ListsVersions || IsEmpty || MajorMinorRegex().Match(version) is not { Success: true } numbers)
            return false;

        var (major, minor) = (numbers.Groups["major"].Value, numbers.Groups["minor"].Value);
        return NumbersRegex().Matches(_title).Any(named => Names(named, major, minor) || minor == "0" && IsLone(named, major))
            || NumbersRegex().Matches(_path).Any(named => Names(named, major, minor));
    }

    private static bool Names(Match named, string major, string minor) =>
        named.Groups["major"].Value == major && named.Groups["minor"].Value == minor;

    /// <summary>A lone number counts only in a title, since an address may hold a date.</summary>
    private static bool IsLone(Match named, string major) =>
        named.Groups["major"].Value == major && !named.Groups["minor"].Success;

    private static IEnumerable<Heading> HeadingsOf(string[] lines)
    {
        foreach (var (i, (line, isCode)) in PageMarkdown.MarkCode(lines).Index())
        {
            var level = line.AsSpan().IndexOfAnyExcept('#');
            if (isCode || level <= 0 || line[level] != ' ')
                continue;

            var text = line[(level + 1)..];
            var version = VersionHeadingRegex().Match(text);
            yield return new Heading(i, level, text, version.Groups["product"].Value, version.Groups["version"].Value);
        }
    }

    /// <summary>A heading of the page. <c>Version</c> is empty when it is not one, and <c>Product</c> is the word before it.</summary>
    private sealed record Heading(int Line, int Level, string Text, string Product, string Version)
    {
        /// <summary>The version that follows <paramref name="product"/>, or empty when the heading is not one of its.</summary>
        public string VersionOf(string product) =>
            Text.StartsWith($"{product} ", StringComparison.OrdinalIgnoreCase)
            && VersionHeadingRegex().Match(Text[(product.Length + 1)..]) is { Success: true } match
            && match.Groups["product"].Length == 0
                ? match.Groups["version"].Value
                : string.Empty;
    }

    /// <summary>A heading that is a version: <c>16.7.0</c>, <c>NUnit 5.0.0 - Sept 27</c>, but not <c>Changes in 5.0</c>.</summary>
    [GeneratedRegex(
        @"^(?:(?<product>[\p{L}.]{1,50}) )?\[?v?(?<version>\d+\.\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.-]+)?)\]?"
        + @"(?:$| ?[-–—:(,\[\d]| (?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec))",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionHeadingRegex();

    [GeneratedRegex(@"^(?<major>\d{1,9})\.(?<minor>\d{1,9})", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MajorMinorRegex();

    /// <summary>
    /// A version in a title or an address: <c>5.8</c>, <c>typescript-5-8</c>, or a lone <c>7</c>. The word that makes it a
    /// prerelease, as in <c>5.8 Beta</c>, is only looked at, not part of the match.
    /// </summary>
    [GeneratedRegex(
        @"(?<![\d.])(?<major>\d{1,9})(?:[.-](?<minor>\d{1,9}))?(?:[.-]\d+)*"
        + @"(?:(?=(?<prerelease>[ .-]?\(?(?:alpha|beta|canary|nightly|pre|preview|rc|release candidate)(?![a-z])))|)",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumbersRegex();
}
