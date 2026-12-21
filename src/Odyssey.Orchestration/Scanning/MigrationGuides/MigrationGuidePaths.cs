using System.Globalization;
using System.Text.RegularExpressions;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// Picks a repository's migration guides from its file paths: one per major its path names, plus one guide that
/// names none, at the root or directly in <c>docs/</c>.
/// </summary>
internal static partial class MigrationGuidePaths
{
    private static readonly string[] DocumentExtensions = [".md", ".mdx", ".rst", ".adoc"];

    private const int MaxMajor = 999;

    /// <summary>The guides among <paramref name="paths"/>, by major, the one that names none last.</summary>
    public static IReadOnlyList<(int? Major, string Path)> Pick(IEnumerable<string> paths)
    {
        var guides = paths
            .Where(IsDocument)
            .Select(path => (Name: MajorOf(path), Path: path))
            .Where(guide => guide.Name.IsGuide)
            .Select(guide => (guide.Name.Major, guide.Path))
            .ToList();

        var tied = guides.Where(g => g.Major is not null).ToList();
        if (tied.Any(g => IsUnderDocs(g.Path)))
        {
            tied = [.. tied.Where(g => IsUnderDocs(g.Path))];
        }

        var untied = guides.Where(g => g.Major is null && IsTopLevel(g.Path));
        return
        [
            .. tied.GroupBy(g => g.Major).OrderBy(g => g.Key).Select(g => ShortestFirst(g).First()),
            .. ShortestFirst(untied).Take(1),
        ];
    }

    private static IEnumerable<(int? Major, string Path)> ShortestFirst(IEnumerable<(int? Major, string Path)> guides) =>
        guides.OrderBy(g => g.Path.Length).ThenBy(g => g.Path, StringComparer.Ordinal);

    private static bool IsDocument(string path) =>
        DocumentExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    private static bool IsUnderDocs(string path) =>
        path.Split('/')[..^1].Any(folder => folder.Equals("docs", StringComparison.OrdinalIgnoreCase));

    private static bool IsTopLevel(string path) =>
        path.Split('/') switch
        {
            [_] => true,
            [var folder, _] => folder.Equals("docs", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    /// <summary>
    /// The major named next to the keyword: in the file's own name, in the nearest folder that holds the keyword,
    /// or in the file's name when that folder is its parent (<c>upgrading/version-16.md</c>).
    /// </summary>
    private static GuideName MajorOf(string path)
    {
        var segments = path.Split('/');
        segments[^1] = Path.GetFileNameWithoutExtension(segments[^1]);

        var nearest = Array.FindLastIndex(segments, segment => KeywordRegex().IsMatch(segment));
        if (nearest < 0)
        {
            return GuideName.None;
        }

        var named = NumberIn(segments[nearest]);
        var isParent = nearest == segments.Length - 2;
        return named.Major is null && isParent ? NumberIn(segments[^1]) : named;
    }

    /// <summary>
    /// The last major a name gives, as in <c>migrating-from-4-to-5</c>. A name that gives a minor or a patch
    /// (<c>8.1.1-Upgrade-Guide</c>) is no major's guide.
    /// </summary>
    private static GuideName NumberIn(string name)
    {
        var numbers = NumberRegex().Matches(name).Select(m => m.Groups["number"].Value).ToList();
        if (numbers.Count == 0)
        {
            return GuideName.Untied;
        }

        var parts = numbers[^1].Split('.');
        return parts.Skip(1).All(part => part.All(c => c == '0'))
               && parts[0][0] != '0'
               && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
               && major <= MaxMajor
            ? new GuideName(IsGuide: true, major)
            : GuideName.None;
    }

    private sealed record GuideName(bool IsGuide, int? Major)
    {
        public static readonly GuideName None = new(IsGuide: false, null);
        public static readonly GuideName Untied = new(IsGuide: true, null);
    }

    [GeneratedRegex("migrat|upgrad|breaking", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeywordRegex();

    /// <summary>A number at the start, after a separator, or after <c>v</c>: <c>16.0-guide</c>, <c>version-16</c>, <c>tov8</c>.</summary>
    [GeneratedRegex(@"(?:^|[-_ ]|v)(?<number>\d+(?:\.\d+)*)(?=$|[-_ ])", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberRegex();
}
