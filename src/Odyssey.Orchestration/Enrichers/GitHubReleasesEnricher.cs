using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>Reads a version's release notes from the GitHub Releases API.</summary>
/// <remarks>
/// Each version is matched against the newest page's real <c>tag_name</c>, since guessing a <c>v</c> misses
/// bare tags, common in .NET: by the package's prefix, then by a part that names the package,
/// then bare, then a lone spelling, then a dropped major.
/// </remarks>
internal sealed partial class GitHubReleasesEnricher(
    IHttpClientFactory httpClientFactory,
    ReleasePageReader releasePages,
    ILogger<GitHubReleasesEnricher> logger,
    TimeProvider timeProvider) : IVersionEnricher
{
    /// <summary>The named HttpClient for the GitHub API.</summary>
    internal const string HttpClientName = "GitHub";

    /// <summary>
    /// How long a repository's release list is reused, so each version of a dependency does not cost a
    /// request. Short because the enricher is a singleton that can outlive a scan: new releases must show
    /// up, and a revoked token must stop reading a private repository.
    /// </summary>
    internal static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The most release pages held at once. Repository URLs come from untrusted input, so the cache needs a cap;
    /// an entry is a page of releases with their bodies, and a full cache is cleared, so it fits many first pages.
    /// </summary>
    internal const int MaxCacheEntries = 256;

    /// <summary>
    /// Keyed by credential too: a private repository answers differently per token, so one caller must not
    /// see another's notes. A null value is a repository GitHub says is not there.
    /// </summary>
    private readonly ExpiringCache<(string Owner, string Repo, AuthCredential Credential, int Page), ReleaseList?> _cache =
        new("GitHub release-list", CacheDuration, MaxCacheEntries, logger, timeProvider);

    private readonly GitHubPace _pace = new(timeProvider);

    /// <inheritdoc/>
    public async Task<VersionEnrichment?> EnrichVersionAsync(
        SourceDescriptor source,
        string version,
        DateTime? releasedAt,
        CancellationToken cancellationToken)
    {
        if (GitHubRepo.Parse(source.Url) is not (var owner, var repoName))
            return null;

        var normalizedVersion = version.TrimVersionPrefix();
        var packageNames = PackageNames(source.PackageId);

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.enricher.github_releases");
        activity?.SetTag("source.url", source.SafeUrl);
        activity?.SetTag("version", version);

        logger.LogDebug("Looking up release notes for {Version} in GitHub Releases at {Owner}/{Repo}", version, owner, repoName);

        try
        {
            var releases = await GetReleaseListAsync(owner, repoName, source.Credential, cancellationToken);

            var release = MatchByName(releases, normalizedVersion, packageNames);
            var bare = MatchBare(releases, normalizedVersion);

            var namesVersions = releases.TagsVersions || releases.Parts.Length > 0;
            var mayBeBeyondPage = releases.HasMore && namesVersions && MayBeOlderThanPage(releases, releasedAt);
            if (release is null && mayBeBeyondPage)
            {
                release = await FindBeyondFirstPageAsync(
                    new GitHubRepo(owner, repoName), source.Credential, releases,
                    new VersionToFind(normalizedVersion, packageNames, releasedAt, bare), cancellationToken);
            }

            release ??= bare
                ?? LoneSpelling(releases, normalizedVersion)
                ?? MatchDroppedMajor(releases, normalizedVersion, releasedAt);

            if (release is null || IsBlank(release.Body))
            {
                ReportMiss(activity, releases, release is not null, owner, repoName, normalizedVersion);
                return null;
            }

            logger.LogInformation("Found GitHub release notes for {Version} at {Owner}/{Repo}", version, owner, repoName);
            activity?.SetStatus(ActivityStatusCode.Ok);
            return await NotesOfAsync(
                new GitHubRepo(owner, repoName), source.Credential, release, normalizedVersion, cancellationToken);
        }
        catch (TransientHttpRequestException ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogDebug(ex, "GitHub Releases lookup for {Owner}/{Repo} version {Version} was rate-limited or hit a temporary error", owner, repoName, version);
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (JsonException ex)
        {
            activity?.SetTag(EnrichmentEnding.SpanTagName, EnrichmentEnding.Unreachable.SpanTag);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw new InvalidDataException(
                $"GitHub Releases for {owner}/{repoName} did not return a release list.", ex);
        }
        catch (Exception ex)
        {
            activity?.SetTag(EnrichmentEnding.SpanTagName, EnrichmentEnding.Unreachable.SpanTag);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    /// <summary>
    /// Tags why no notes were found, and logs it at Debug: the scan summary counts these per reason. Releases
    /// whose tags read as no version mean a tag style this enricher does not know yet.
    /// </summary>
    private void ReportMiss(
        Activity? activity, ReleaseList releases, bool releaseFound, string owner, string repo, string version)
    {
        var ending = releases.Published.Length == 0 ? EnrichmentEnding.NoSource
            : !releaseFound && !releases.TagsVersions ? EnrichmentEnding.Unreadable
            : EnrichmentEnding.Absent;

        activity?.SetTag(EnrichmentEnding.SpanTagName, ending.SpanTag);

        if (ending == EnrichmentEnding.Unreadable)
        {
            logger.LogDebug(
                "GitHub Releases at {Url} lists {Count} release(s), but no tag looks like a version (for example '{SampleTag}'), so none matches {Version}. This enricher does not know the repository's tag style.",
                ReleasesPageUrl(owner, repo), releases.Published.Length, releases.Published[0].TagName, version);
        }
        else if (ending == EnrichmentEnding.Absent)
        {
            logger.LogDebug(
                "GitHub Releases at {Url} has no release notes for {Version}.",
                ReleasesPageUrl(owner, repo), version);
        }
    }

    /// <summary>
    /// Whether the version's release could be past the page. One published well after the page's oldest release
    /// would be on it; one with no date, or a page with none, cannot be placed.
    /// </summary>
    private static bool MayBeOlderThanPage(ReleaseList releases, DateTime? releasedAt) =>
        releasedAt is not { } publishedAt
        || releases.OldestPublishedAt is not { } oldest
        || publishedAt - oldest.UtcDateTime <= ReleaseDateWindow;

    /// <summary>
    /// Some repositories fill an empty release with a placeholder such as <c>&amp;nbsp;</c> or a zero-width space.
    /// The body is decoded for this check only; the stored notes stay as GitHub sent them.
    /// </summary>
    private static bool IsBlank(string? body) =>
        WebUtility.HtmlDecode(body ?? "").All(c => char.IsWhiteSpace(c) || ZeroWidthChars.Contains(c));

    private static string ReleasesPageUrl(string owner, string repo) => new GitHubRepo(owner, repo).ReleasesPageUrl;

    /// <summary>One page of a repository's releases, as the cache holds it.</summary>
    /// <param name="HasMore">Whether the page came back full, so releases exist beyond it.</param>
    /// <param name="Published">The page's releases that are not drafts.</param>
    /// <param name="TagsVersions">Whether any published tag reads as a version.</param>
    /// <param name="Parts">The parts of the page's releases that name one package and version.</param>
    /// <param name="OldestPublishedAt">When the page's oldest published release came out, if GitHub dated any.</param>
    private sealed record ReleaseList(
        bool HasMore, GitHubRelease[] Published, bool TagsVersions, ReleasePart[] Parts, DateTimeOffset? OldestPublishedAt)
    {
        public HashSet<string> TagNames => field ??= [.. Published.Select(release => release.TagName)];
    }

    private sealed record ReleasePart(GitHubRelease Release, ReleaseEntry Entry)
    {
        public bool IsIn(GitHubRelease release) => ReferenceEquals(Release, release);
    }

    private sealed record GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string TagName { get; set; } = string.Empty;

        /// <summary>GitHub sends null for a release without text.</summary>
        [JsonPropertyName("body")]
        [AllowNull]
        public string Body { get; set => field = value ?? string.Empty; } = string.Empty;

        [JsonPropertyName("html_url")]
        public string HtmlUrl { get; set; } = string.Empty;

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }

        [JsonPropertyName("published_at")]
        public DateTimeOffset? PublishedAt { get; set; }

        /// <summary>The page of the release list it came on, from 1; 0 when it was looked up by its tag.</summary>
        [JsonIgnore]
        public int Page { get; set; }

        /// <summary>What the body is about. A tag that names the package leaves it unspecified.</summary>
        [JsonIgnore]
        public NotesScope Scope { get; private init; } = NotesScope.WholeRepository;

        public GitHubRelease NamedByItsTag() => this with { Scope = NotesScope.Unspecified };

        /// <summary>This release with only one package's part of its body.</summary>
        public GitHubRelease NarrowedTo(ReleaseEntry[] entries) =>
            this with { Body = ReleaseEntry.TextOf(entries, Body), Scope = NotesScope.PackageOnly };
    }
}
