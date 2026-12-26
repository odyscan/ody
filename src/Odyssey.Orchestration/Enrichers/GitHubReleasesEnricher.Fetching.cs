using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubReleasesEnricher
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>GitHub's maximum page size. Newest first, so for most repositories one page is the whole history.</summary>
    private const int PageSize = 100;

    /// <summary>
    /// How many pages are read for a dated version before its tag is looked up instead. Packages that share a
    /// repository share its pages, so a monorepo's old versions cost a few page reads, not a lookup each.
    /// </summary>
    private const int MaxPages = 10;

    /// <summary>The newest page of releases. Throws when the source could not be read at all.</summary>
    private async Task<ReleaseList> GetReleaseListAsync(
        string owner, string repo, AuthCredential credential, CancellationToken cancellationToken) =>
        await GetReleasePageAsync(owner, repo, credential, 1, cancellationToken)
        ?? throw new HttpRequestException(
            $"GitHub repository {owner}/{repo} was not found; check the source URL, or its credential if the repository is private.",
            null,
            HttpStatusCode.NotFound);

    /// <summary>One page of releases, newest first, or <c>null</c> where GitHub says it is not there.</summary>
    private async Task<ReleaseList?> GetReleasePageAsync(
        string owner, string repo, AuthCredential credential, int page, CancellationToken cancellationToken)
    {
        var key = (owner.ToLowerInvariant(), repo.ToLowerInvariant(), credential, page);

        return await _cache.GetOrAddAsync(
            key,
            async token =>
            {
                var fetched = await FetchReleaseListAsync(owner, repo, credential, page, token);
                if (fetched is { Published.Length: 0 } && page == 1)
                {
                    logger.LogInformation(
                        "GitHub Releases at {Url} lists no releases, so no version gets release notes from it.",
                        ReleasesPageUrl(owner, repo));
                }

                return (fetched, true);
            },
            cancellationToken);
    }

    /// <summary>
    /// The release of a version that may be past the first page: on the older pages when it is dated, else by its
    /// tag. Nothing is read when page 1 holds a bare tag and shows no prefix or shared release that could beat it.
    /// </summary>
    private async Task<GitHubRelease?> FindBeyondFirstPageAsync(
        GitHubRepo repo, AuthCredential credential, ReleaseList firstPage, VersionToFind version,
        CancellationToken cancellationToken)
    {
        var learnedPrefix = LearnedPrefix(firstPage, version.PackageNames);
        if (version.BareOnFirstPage is not null && learnedPrefix is null && firstPage.Parts.Length == 0)
            return null;

        var older = version.ReleasedAt is { } dated
            ? await FindOnOlderPagesAsync(
                repo, credential,
                new OlderPagesLookup(version.Version, version.PackageNames, dated, version.BareOnFirstPage is null, learnedPrefix),
                cancellationToken)
            : OlderPagesResult.Unsettled(null);
        if (older.IsSettled)
            return older.Release;

        var tags = LookupTags(version.Version, learnedPrefix, version.BareOnFirstPage, BareConvention(firstPage));
        var existing = await ExistingAsync(repo, tags, cancellationToken);
        return await TryFetchTagAsync(repo.Owner, repo.Name, existing, credential, cancellationToken) is { } tagged
            ? MatchByName(ToReleaseList([tagged], page: 0), version.Version, version.PackageNames) ?? tagged
            : older.Release;
    }

    /// <summary>
    /// The version's release on the pages after the first, read while it may be older than the last page read. The
    /// first bare tag waits as a fallback while a prefix is known or releases are shared, since it may be a sibling's
    /// and a release that names the package may come later. No lone spelling, for the same reason.
    /// </summary>
    private async Task<OlderPagesResult> FindOnOlderPagesAsync(
        GitHubRepo repo, AuthCredential credential, OlderPagesLookup lookup, CancellationToken cancellationToken)
    {
        GitHubRelease? bare = null;
        for (var page = 2; page <= MaxPages; page++)
        {
            if (await TryGetOlderPageAsync(repo, credential, page, cancellationToken) is not { } older)
                return OlderPagesResult.Unsettled(bare);

            if (MatchByName(older, lookup.Version, lookup.PackageNames) is { } named)
                return OlderPagesResult.Settled(named);

            bare ??= lookup.BareAllowed ? MatchBare(older, lookup.Version) : null;
            if (bare is not null && lookup.LearnedPrefix is null && older.Parts.Length == 0)
                return OlderPagesResult.Settled(bare);

            if (!older.HasMore)
                return OlderPagesResult.Settled(bare);

            if (!MayBeOlderThanPage(older, lookup.ReleasedAt))
                break;
        }

        return OlderPagesResult.Unsettled(bare);
    }

    /// <summary>
    /// An older page, or <c>null</c> when GitHub says it is not there or answered with a temporary failure: the
    /// version's tag is then looked up, as it was before pages were read.
    /// </summary>
    private async Task<ReleaseList?> TryGetOlderPageAsync(
        GitHubRepo repo, AuthCredential credential, int page, CancellationToken cancellationToken)
    {
        try
        {
            return await GetReleasePageAsync(repo.Owner, repo.Name, credential, page, cancellationToken);
        }
        catch (TransientHttpRequestException ex)
        {
            logger.LogDebug(ex, "GitHub release page {Page} of {Owner}/{Repo} failed; looking the tag up instead", page, repo.Owner, repo.Name);
            ReadGaps.Report();
            return null;
        }
    }

    /// <summary>The version a lookup is for, its package's tag names, its publish date, and page 1's bare tag for it.</summary>
    private sealed record VersionToFind(
        string Version, string[] PackageNames, DateTime? ReleasedAt, GitHubRelease? BareOnFirstPage);

    /// <summary>
    /// What the older pages are searched by. <c>BareAllowed</c> is false when page 1 already holds a bare tag, so
    /// only a prefixed one can beat it; <c>LearnedPrefix</c> is the package's tag prefix page 1 shows, if any.
    /// </summary>
    private sealed record OlderPagesLookup(
        string Version, string[] PackageNames, DateTime ReleasedAt, bool BareAllowed, string? LearnedPrefix);

    /// <summary>
    /// The older pages' answer. <c>Settled</c>: found, or the list ended, so no tag lookup is needed. <c>Bare</c> is
    /// the fallback when the tag lookup finds nothing.
    /// </summary>
    private sealed record OlderPagesResult(GitHubRelease? Release, bool IsSettled)
    {
        public static OlderPagesResult Settled(GitHubRelease? release) => new(release, true);

        public static OlderPagesResult Unsettled(GitHubRelease? bare) => new(bare, false);
    }

    /// <summary>One page of the repository's releases, or <c>null</c> where GitHub says it is not there.</summary>
    private async Task<ReleaseList?> FetchReleaseListAsync(
        string owner, string repo, AuthCredential credential, int page, CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            page == 1 ? $"repos/{owner}/{repo}/releases?per_page={PageSize}" : $"repos/{owner}/{repo}/releases?page={page}&per_page={PageSize}");
        credential.ApplyTo(request);

        var slug = $"{owner}/{repo}";

        await _pace.WaitAsync(credential, cancellationToken);
        using var response = await httpClient.SendOrThrowOnWireFailureAsync(
            request, $"GitHub release list for {slug}", cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.ThrowIfTransient(credential, logger, $"the release list of {slug}", timeProvider);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"GitHub Releases at {ReleasesPageUrl(owner, repo)} returned {(int)response.StatusCode}; check the credential configured for this source.",
                null,
                response.StatusCode);
        }

        return ToReleaseList(await response.Content.ReadFromJsonAsync<GitHubRelease[]>(JsonOptions, cancellationToken) ?? [], page);
    }

    /// <summary>
    /// The page's published releases, and whether any tag reads as a version. A page of only tags like
    /// <c>nightly</c> means a tag style we cannot read, not missing notes.
    /// </summary>
    private static ReleaseList ToReleaseList(GitHubRelease[] releases, int page)
    {
        var published = Array.FindAll(releases, release => !release.Draft);
        foreach (var release in published)
        {
            release.Page = page;
        }

        var pageWasFull = releases.Length == PageSize;
        return new ReleaseList(
            pageWasFull,
            published,
            published.Any(release => VersionTagRegex().IsMatch(release.TagName)),
            PartsOf(published),
            published.Min(release => release.PublishedAt));
    }

    /// <summary>Asks the tag endpoint for each tag in turn, for the rare version older than a full page.</summary>
    private async Task<GitHubRelease?> TryFetchTagAsync(
        string owner, string repo, IEnumerable<string> tags, AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(HttpClientName);

        foreach (var tag in tags)
        {
            if (!tag.TryToUrlPathSegment(out var segment))
            {
                logger.LogWarning(
                    "Skipping a GitHub release tag lookup for {Owner}/{Repo}: {Reason}",
                    owner, repo, UriPathSegmentExtensions.UnusableSegmentMessage(tag));
                continue;
            }

            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"repos/{owner}/{repo}/releases/tags/{segment}");
            credential.ApplyTo(request);

            var escapedLookup = $"{owner}/{repo} {segment}";

            await _pace.WaitAsync(credential, cancellationToken);
            using var response = await httpClient.SendOrThrowOnWireFailureAsync(
                request, $"GitHub release tag lookup for {escapedLookup}", cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
                continue;

            response.ThrowIfTransient(credential, logger, escapedLookup, timeProvider);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug(
                    "GitHub Releases API returned {Status} for {Lookup}; not retrying",
                    (int)response.StatusCode, escapedLookup);
                continue;
            }

            if (await response.Content.ReadFromJsonAsync<GitHubRelease>(JsonOptions, cancellationToken) is { Draft: false } release)
                return release;
        }

        return null;
    }
}
