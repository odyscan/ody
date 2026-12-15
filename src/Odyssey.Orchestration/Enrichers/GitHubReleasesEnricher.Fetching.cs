using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubReleasesEnricher
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>GitHub's maximum page size. Newest first, so for most repositories one page is the whole history.</summary>
    private const int PageSize = 100;

    /// <summary>The newest page of releases. Throws when the source could not be read at all.</summary>
    private async Task<ReleaseList> GetReleaseListAsync(
        string owner, string repo, AuthCredential credential, CancellationToken cancellationToken)
    {
        var key = (owner.ToLowerInvariant(), repo.ToLowerInvariant(), credential);

        var releases = await _cache.GetOrAddAsync(
            key,
            async token =>
            {
                var fetched = await FetchReleaseListAsync(owner, repo, credential, token);
                if (fetched is { Published.Length: 0 })
                {
                    logger.LogInformation(
                        "GitHub Releases at {Url} lists no releases, so no version gets release notes from it.",
                        ReleasesPageUrl(owner, repo));
                }

                return (fetched, true);
            },
            cancellationToken);

        return releases ?? throw new HttpRequestException(
            $"GitHub repository {owner}/{repo} was not found; check the source URL, or its credential if the repository is private.",
            null,
            HttpStatusCode.NotFound);
    }

    /// <summary>The repository's newest page of releases, or <c>null</c> where GitHub says it is not there.</summary>
    private async Task<ReleaseList?> FetchReleaseListAsync(
        string owner, string repo, AuthCredential credential, CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"repos/{owner}/{repo}/releases?per_page={PageSize}");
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
