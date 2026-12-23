using System.Text.RegularExpressions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// The guides in a repository, by major, and the folders under its <c>packages</c>, which tell one package's guide
/// from another's.
/// </summary>
public sealed partial record MigrationGuideListing(
    IReadOnlyList<MigrationGuide> Guides, IReadOnlyList<string> PackageFolders)
{
    private static readonly HashSet<string> WordsOfAnyPath =
    [
        "app", "breaking", "changes", "doc", "docs", "from", "guide", "guides", "migrate", "migrating", "migration", "site",
        "source", "src", "to", "upgrade", "upgrading", "version", "website",
    ];

    /// <summary>
    /// The guides for <paramref name="package"/>, one per major: the one whose path has the most words of the package's
    /// name, then the shortest. A guide that names only other packages is left out; one that names a package whose
    /// words are all in this one's name (<c>data-grid</c> for <c>data-grid-pro</c>) is not.
    /// </summary>
    public IReadOnlyList<MigrationGuide> For(string package)
    {
        var folders = PackageFolders.Select(NamingWordsOf).ToList();
        var shared = folders.SelectMany(words => words)
            .CountBy(word => word)
            .Where(word => word.Value > folders.Count / 2.0)
            .Select(word => word.Key)
            .ToHashSet();

        var own = NamingWordsOf(WithoutScope(package)).Except(shared).ToHashSet();
        var packages = folders
            .Select(words => words.Except(shared).ToHashSet())
            .Append(own)
            .Where(words => words.Count > 0)
            .ToList();

        return
        [
            .. Guides
                .Select(guide => (Guide: guide, Path: NamingWordsOfPath(PathOf(guide))))
                .Where(guide => !NamesOnlyOthers(guide.Path))
                .GroupBy(guide => guide.Guide.Major)
                .Select(major => major
                    .OrderByDescending(guide => own.Count(guide.Path.Contains))
                    .ThenBy(guide => guide.Guide.Url.Length)
                    .ThenBy(guide => guide.Guide.Url, StringComparer.Ordinal)
                    .First().Guide),
        ];

        bool NamesOnlyOthers(HashSet<string> path)
        {
            var named = packages.Where(words => words.IsSubsetOf(path)).ToList();
            return named.Count > 0 && !named.Any(words => words.IsSubsetOf(own));
        }
    }

    /// <summary>Whether a guide's path has a word that could be a package's name.</summary>
    internal static bool CouldNameAPackage(string path) => NamingWordsOfPath(path).Count > 0;

    private static string WithoutScope(string package) => package[(package.LastIndexOf('/') + 1)..];

    private static string PathOf(MigrationGuide guide)
    {
        const string head = "/blob/HEAD/";
        return Uri.UnescapeDataString(guide.Url[(guide.Url.IndexOf(head, StringComparison.Ordinal) + head.Length)..]);
    }

    private static HashSet<string> NamingWordsOfPath(string path) => NamingWordsOf(Path.ChangeExtension(path, null));

    private static HashSet<string> NamingWordsOf(string text) =>
        [.. WordRegex().Matches(text).Select(word => word.Value.ToLowerInvariant()).Except(WordsOfAnyPath)];

    /// <summary>A word, but not a number or a version such as <c>v5</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?!v?\p{N}+(?![\p{L}\p{N}]))[\p{L}\p{N}]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordRegex();
}
