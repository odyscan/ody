using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Security;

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
    /// The version's release on the pages after the first, read while it may be older than the last page read.
    /// <c>Concluded</c> only when found or the list ended: GitHub does not order releases strictly by date, so a
    /// page past the version's date is no proof, and its tag is then looked up. No lone spelling: a sibling package
    /// can start at an old version number, on a newer page.
    /// </summary>
    private async Task<(GitHubRelease? Release, bool Concluded)> FindOnOlderPagesAsync(
        GitHubRepo repo, AuthCredential credential, string version, string[] packageNames,
        DateTime? releasedAt, bool bareOnFirstPage, CancellationToken cancellationToken)
    {
        if (releasedAt is null)
            return (null, false);

        for (var page = 2; page <= MaxPages; page++)
        {
            if (await GetReleasePageAsync(repo.Owner, repo.Name, credential, page, cancellationToken) is not { } older)
                return (null, false);

            var release = MatchByPrefix(older, version, packageNames)
                ?? (bareOnFirstPage ? null : MatchBare(older, version));
            if (release is not null)
                return (release, true);

            if (!older.HasMore)
                return (null, true);

            if (!MayBeOlderThanPage(older, releasedAt))
                return (null, false);
        }

        return (null, false);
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

        return ToReleaseList(await response.Content.ReadFromJsonAsync<GitHubRelease[]>(JsonOptions, cancellationToken) ?? []);
    }

    /// <summary>
    /// The page's published releases, and whether any tag reads as a version. A page of only tags like
    /// <c>nightly</c> means a tag style we cannot read, not missing notes.
    /// </summary>
    private static ReleaseList ToReleaseList(GitHubRelease[] releases)
    {
        var published = Array.FindAll(releases, release => !release.Draft);

        var pageWasFull = releases.Length == PageSize;
        return new ReleaseList(
            pageWasFull,
            published,
            published.Any(release => VersionTagRegex().IsMatch(release.TagName)),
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
