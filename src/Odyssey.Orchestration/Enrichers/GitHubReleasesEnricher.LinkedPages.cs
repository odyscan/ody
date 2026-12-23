using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.ReleasePages;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubReleasesEnricher
{
    /// <summary>How long after its first release an article may still be linked by a patch.</summary>
    private static readonly TimeSpan ArticleLifetime = TimeSpan.FromDays(365);

    /// <summary>
    /// The release's notes, read from the web page it leaves them to when it has none of its own. When that page may
    /// answer later, the release's own text is given as weak notes, so a later scan asks again.
    /// </summary>
    private async Task<VersionEnrichment> NotesOfAsync(
        GitHubRepo repo, AuthCredential credential, GitHubRelease release, string version, CancellationToken cancellationToken)
    {
        var own = new VersionEnrichment(
            ScanSourceType.GitHubReleases, release.Body, release.HtmlUrl, EnrichmentKind.PublishedRelease)
        {
            Scope = release.Scope,
        };
        if (release.Scope == NotesScope.PackageOnly || ReleasePageLink.Of(release.Body) is not { } link)
            return own;

        var answer = await releasePages.ReadAsync(link, cancellationToken);
        if (answer.MayAnswerLater)
            return own with { Kind = EnrichmentKind.Unspecified };

        if (answer.Page?.SectionOf(version) is { } section)
            return FromPage(section);

        if (answer.Page?.IsArticleAbout(version) != true)
            return own;

        return await IsFirstToLinkAsync(repo, credential, release, link, cancellationToken) switch
        {
            true => FromPage(answer.Page.Text),
            false => own,
            null => own with { Kind = EnrichmentKind.Unspecified },
        };

        VersionEnrichment FromPage(string text) => own with { Text = text, Url = link.AbsoluteUri };
    }

    /// <summary>
    /// Whether no earlier stable release of the package links the same article, which is about the first one that does;
    /// null when GitHub did not answer. Earlier by version, since a release can be published again later. False when
    /// that cannot be told: a release found by its tag alone, or more than <see cref="MaxPages"/> pages.
    /// </summary>
    private async Task<bool?> IsFirstToLinkAsync(
        GitHubRepo repo, AuthCredential credential, GitHubRelease release, Uri link, CancellationToken cancellationToken)
    {
        for (var number = release.Page; number is > 0 and <= MaxPages; number++)
        {
            if (await TryGetOlderPageAsync(repo, credential, number, cancellationToken) is not { } page)
                return null;
            if (LinksEarlier(page, release, link))
                return false;
            if (!page.HasMore || page.OldestPublishedAt < release.PublishedAt - ArticleLifetime)
                return true;
        }

        return false;
    }

    private static bool LinksEarlier(ReleaseList releases, GitHubRelease release, Uri link) =>
        Array.Exists(releases.Published, other =>
            !other.Prerelease
            && VersionNormalizer.Compare(VersionOf(other), VersionOf(release)) < 0
            && TextPrefix(other.TagName).Equals(TextPrefix(release.TagName), StringComparison.OrdinalIgnoreCase)
            && ReleasePageLink.Of(other.Body) is { } otherLink
            && ArticleAddress(otherLink) == ArticleAddress(link));

    private static string ArticleAddress(Uri link) => link.GetLeftPart(UriPartial.Query).TrimEnd('/');

    private static string VersionOf(GitHubRelease release) => WithoutTextPrefix(release.TagName).ToString();

    private static ReadOnlySpan<char> TextPrefix(string tag) => tag.AsSpan(0, tag.Length - WithoutTextPrefix(tag).Length);
}
