using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Discovery.KnownSources;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// Reads a version's section from a GitHub repository's changelog file, from the changelog file a published npm
/// package ships, on <c>cdn.jsdelivr.net</c>, or from a web page of <see cref="KnownSourceList"/>. Any other source is
/// ignored.
/// </summary>
internal sealed partial class GitHubChangelogEnricher(
    IHttpClientFactory httpClientFactory,
    ReleasePageReader releasePages,
    ILogger<GitHubChangelogEnricher> logger,
    TimeProvider timeProvider) : IVersionEnricher
{
    /// <summary>The named HttpClient for any URL a source names.</summary>
    internal const string HttpClientName = "Default";

    /// <summary>
    /// How long a repository's changelog is reused, so each version of a dependency does not fetch and
    /// parse the same file again. Short because the enricher is a singleton that can outlive a scan: new
    /// sections must show up, and a revoked token must stop reading a private repository.
    /// </summary>
    internal static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The most changelogs held at once. Repository URLs come from untrusted input, so the cache needs a
    /// cap. At the bounds below an entry holds about 5 MB, so 20 entries stay near 105 MB.
    /// </summary>
    internal const int MaxCacheEntries = 20;

    /// <summary>
    /// The largest changelog cached, in characters; big enough for Angular's, over a megabyte and growing. A file
    /// under <see cref="MaxChangelogBytes"/> can still be too costly to keep.
    /// </summary>
    internal const int MaxCacheableChars = 2 * 1024 * 1024;

    /// <summary>
    /// The most lines cached for one changelog. Each line costs about 40 bytes on its own, so a file of
    /// short lines costs far more than its size.
    /// </summary>
    internal const int MaxCacheableLines = 30_000;

    /// <summary>
    /// Keyed by credential too, since a private repository answers per token. A null value (no changelog at
    /// any path) is cached as well: transient answers throw before it is stored, and a repository with no
    /// changelog would otherwise cost a request per candidate per version.
    /// </summary>
    private readonly ExpiringCache<(string Owner, string Repo, string FileUrl, AuthCredential Credential), Changelog?> _cache =
        new("GitHub changelog", CacheDuration, MaxCacheEntries, logger, timeProvider);

    private sealed record Changelog(string Url, ChangelogText Text);

    private static readonly ScanSourceType[] EnrichableSourceTypes = [ScanSourceType.GitHubReleases, ScanSourceType.Changelog];

    /// <inheritdoc/>
    public async Task<VersionEnrichment?> EnrichVersionAsync(
        SourceDescriptor source,
        string version,
        DateTime? releasedAt,
        CancellationToken cancellationToken)
    {
        if (!EnrichableSourceTypes.Contains(source.Type))
            return null;

        var repository = GitHubRepo.Parse(source.Url);
        var isListedPage = repository is null && KnownSourceList.HasPage(source.Url);
        if (repository is null && !isListedPage && !IsPackageFile(source.Url))
            return null;

        var normalizedVersion = version.TrimVersionPrefix();

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.enricher.changelog");
        activity?.SetTag("source.url", source.SafeUrl);
        activity?.SetTag("version", version);

        try
        {
            var enrichment = isListedPage
                ? await ReadListedPageAsync(source.Url, normalizedVersion, activity, cancellationToken)
                : await ReadFileAsync(repository, source, normalizedVersion, activity, cancellationToken);
            if (enrichment is not null)
                activity?.SetStatus(ActivityStatusCode.Ok);
            return enrichment;
        }
        catch (TransientHttpRequestException ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogDebug(ex, "Changelog lookup for {Url} version {Version} was rate-limited or hit a temporary error", source.SafeUrl, version);
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            activity?.SetTag(EnrichmentEnding.SpanTagName, EnrichmentEnding.Unreachable.SpanTag);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    /// <summary>The version's section of the repository's changelog file, or of the package's when there is no repository.</summary>
    private async Task<VersionEnrichment?> ReadFileAsync(
        GitHubRepo? repository, SourceDescriptor source, string version, Activity? activity, CancellationToken cancellationToken)
    {
        var changelog = repository is (var owner, var repoName)
            ? await GetChangelogAsync(owner, repoName, NamedFileUrl(source.Url), source.Credential, cancellationToken)
            : await GetPackageFileAsync(source.Url, cancellationToken);
        if (changelog is null)
        {
            activity?.SetTag(EnrichmentEnding.SpanTagName, EnrichmentEnding.NoSource.SpanTag);
            return null;
        }

        var section = changelog.Text.SectionOf(version);
        var enrichment = string.IsNullOrEmpty(section)
            ? null
            : SectionNotes(changelog, section, changelog.Url, source.PackageId);
        if (enrichment is null && repository is not null)
            enrichment = await ReadAtTagAsync(changelog, version, source, cancellationToken);

        if (enrichment is null)
            RecordMiss(changelog.Url, changelog.Text.Length, version, isReadable: changelog.Text.LacksOnly(version), activity);
        return enrichment;
    }

    /// <summary>
    /// A section of <paramref name="changelog"/>, read from <paramref name="url"/>. One that only says where to look is
    /// not about the package alone, so it does not replace the release's notes.
    /// </summary>
    private static VersionEnrichment SectionNotes(Changelog changelog, string section, string url, string? packageId) =>
        new(ScanSourceType.Changelog, section, url, EnrichmentKind.ChangelogSection)
        {
            Scope = DefaultBranchFile(changelog.Url) is (_, var path) && !path.Contains('/') ? NotesScope.WholeRepository
                : IsInFolderOf(packageId, changelog.Url) && HasNotes(section) ? NotesScope.PackageOnly
                : NotesScope.Unspecified,
        };

    /// <summary>Whether a section says anything under its heading besides where to look.</summary>
    private static bool HasNotes(string section) =>
        section.Split('\n', 2) is [_, var body] && ReleasePageLink.SaysMoreThanWhereToLook(body);

    /// <summary>The repository's changelog, or <c>null</c> when no candidate path has one.</summary>
    /// <remarks>
    /// A rate limit and a denial throw, so neither is cached: either can stop being true within the cache
    /// window. A private repository may answer 404 instead of 403, and that is cached as plain absence.
    /// </remarks>
    private async Task<Changelog?> GetChangelogAsync(
        string owner, string repo, string fileUrl, AuthCredential credential, CancellationToken cancellationToken)
    {
        var key = (owner.ToLowerInvariant(), repo.ToLowerInvariant(), fileUrl, credential);

        return await _cache.GetOrAddAsync(
            key,
            async token =>
            {
                var namesOneFile = fileUrl.Length > 0;
                var (hit, denied) = namesOneFile
                    ? await TryFetchFileAsync(fileUrl, credential, token)
                    : await TryFetchChangelogAsync(owner, repo, credential, token);

                if (hit is null && denied)
                {
                    throw new HttpRequestException(namesOneFile
                        ? $"The changelog {fileUrl} returned 401/403; check the credential "
                            + "configured for this source."
                        : $"A changelog file for {owner}/{repo} returned 401/403; check the credential "
                            + "configured for this source.");
                }

                if (hit is null && namesOneFile)
                    logger.LogInformation("Changelog {Url} was not found.", fileUrl.ToCredentialSafeUrl());
                else if (hit is null)
                    logger.LogInformation("GitHub repository {Owner}/{Repo} has no changelog at any path this enricher checks.", owner, repo);

                var parsed = hit is { } found ? Parse(found.Url, found.Content) : null;
                return (parsed, parsed is null || IsCacheable(parsed));
            },
            cancellationToken);
    }

    /// <summary>
    /// The changelog a published package ships, read anonymously. Not cached: each version's file is read once, and
    /// would push out repository changelogs that many versions share.
    /// </summary>
    private async Task<Changelog?> GetPackageFileAsync(string url, CancellationToken cancellationToken)
    {
        var (hit, _) = await TryFetchFileAsync(url, AuthCredential.None, cancellationToken);
        return hit is { } found ? Parse(found.Url, found.Content) : null;
    }

    /// <summary>
    /// Whether this changelog is small enough to cache. A bigger one is still served, at the cost of a
    /// fetch per version.
    /// </summary>
    private bool IsCacheable(Changelog changelog)
    {
        if (changelog.Text.Length <= MaxCacheableChars && changelog.Text.LineCount <= MaxCacheableLines)
            return true;

        logger.LogDebug(
            "Changelog {Url} ({Length} characters, {Lines} lines) is too large to cache; using it "
            + "without caching.",
            changelog.Url.ToCredentialSafeUrl(), changelog.Text.Length, changelog.Text.LineCount);
        return false;
    }

    private static Changelog Parse(string url, string content) => new(url, new ChangelogText(content));

    /// <summary>
    /// Tags and logs why the changelog at <paramref name="url"/> gave <paramref name="version"/> no section:
    /// <paramref name="isReadable"/> when it has sections for other versions.
    /// </summary>
    private void RecordMiss(string url, int length, string version, bool isReadable, Activity? activity)
    {
        activity?.SetTag(
            EnrichmentEnding.SpanTagName, (isReadable ? EnrichmentEnding.Absent : EnrichmentEnding.Unreadable).SpanTag);
        if (isReadable)
            logger.LogDebug("Changelog {Url} has no section for {Version}.", url.ToCredentialSafeUrl(), version);
        else
            LogUnreadable(url, length, version);
    }

    /// <summary>Content arrived but no section for this version could be read from it.</summary>
    private void LogUnreadable(string url, int length, string version) =>
        logger.LogDebug(
            "Fetched changelog {Url} ({Length} characters) but found no section for version "
            + "{Version}; this source gives that version no notes.",
            url.ToCredentialSafeUrl(), length, version);
}
