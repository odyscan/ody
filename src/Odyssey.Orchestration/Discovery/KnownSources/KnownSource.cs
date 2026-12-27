using System.Text.RegularExpressions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.ReleasePages;

namespace Odyssey.Orchestration.Discovery.KnownSources;

/// <summary>
/// Where <c>known-sources.json</c> says a package's notes are: a GitHub repository, read instead of the one the package
/// names, or a web page that lists every version, read beside it.
/// </summary>
public sealed partial record KnownSource
{
    private KnownSource()
    {
    }

    public GitHubRepo? Repository { get; private init; }

    /// <summary>The page as a source to save, or null when the entry is a repository.</summary>
    public DiscoveredEnrichmentSource? Page { get; private init; }

    /// <summary>
    /// The other products in the package, as <see cref="Page"/> names them in its headings. Each has a section of its
    /// own for a version.
    /// </summary>
    internal IReadOnlyList<string> OtherProducts { get; private init; } = [];

    /// <summary>
    /// Takes only <c>owner/repo</c> or a full <c>https</c> address outside GitHub, so every entry is written the same
    /// way. Null for anything else.
    /// </summary>
    internal static KnownSource? Parse(string text)
    {
        if (GitHubRepo.Parse(text) is { } repository && repository.FullName == text)
            return new KnownSource { Repository = repository };

        return ReleasePageLink.Readable(text) is { } page && page.AbsoluteUri == text
            ? new KnownSource { Page = new(ScanSourceType.Changelog, text, "Changelog page", string.Empty, IsVerified: false) }
            : null;
    }

    /// <summary>
    /// Null unless the entry has a page and different product names of one or two words. Report items open with the
    /// name, and the classifier takes any other for prose.
    /// </summary>
    internal static KnownSource? Parse(ListedPage entry) =>
        Parse(entry.Page) is { Page: not null } source
        && entry.OtherProducts.Count > 0
        && entry.OtherProducts.All(product => product is not null && ProductNameRegex().IsMatch(product))
        && entry.OtherProducts.Distinct(StringComparer.OrdinalIgnoreCase).Count() == entry.OtherProducts.Count
            ? source with { OtherProducts = entry.OtherProducts }
            : null;

    /// <summary>
    /// Whether <paramref name="saved"/> lacks the listed page, or differs from what the listed repository gives: its
    /// releases for every version, and no other repository. A list that names a repository by its old name keeps this
    /// true, so the package is looked up in every scan.
    /// </summary>
    public bool IsMissingFrom(IReadOnlyList<DiscoveredEnrichmentSource> saved)
    {
        if (Page is not null)
            return !saved.Any(source => source.Type == Page.Type && source.Url == Page.Url);

        return !saved.Any(source => source is { Type: ScanSourceType.GitHubReleases, FirstVersion: null } && IsInRepository(source) is true)
            || saved.Any(source => IsInRepository(source) is false);
    }

    [GeneratedRegex(@"^\p{L}[\p{L}\p{N}']*(?: [\p{L}\p{N}']+)?$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProductNameRegex();

    /// <summary>Null when the source is not on GitHub.</summary>
    private bool? IsInRepository(DiscoveredEnrichmentSource source) =>
        GitHubRepo.Parse(source.Url)?.FullName.Equals(Repository?.FullName, StringComparison.OrdinalIgnoreCase);
}
