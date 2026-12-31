using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubChangelogEnricher
{
    private static readonly string[] FallbackBranches = ["main", "master"];

    /// <summary>
    /// Cap for a changelog fetch. The whole file is fetched, so it must fit a long-lived project's
    /// changelog; Angular's is over a megabyte.
    /// </summary>
    internal const int MaxChangelogBytes = 4 * 1024 * 1024;

    /// <summary>
    /// The raw URL of the file a <c>github.com/{owner}/{repo}/blob/{ref}/{path}</c> source names, when it is
    /// Markdown or has a changelog name; empty for a repository URL, whose changelog is searched for. This
    /// is how a monorepo package's own changelog is found.
    /// </summary>
    private static string NamedFileUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        && IsChangelogFile(uri.Segments[^1])
            ? uri.ToGitHubFileUrl() ?? string.Empty
            : string.Empty;

    /// <summary>A file in a published npm package, as <see cref="NpmPackageChangelogLocator"/> names it. Read anonymously.</summary>
    private static bool IsPackageFile(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Equals("cdn.jsdelivr.net", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.StartsWith("/npm/", StringComparison.Ordinal);

    private static bool IsChangelogFile(string name) =>
        name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        || ChangelogFileNames.All.Contains(name, StringComparer.OrdinalIgnoreCase);

    private async Task<((string Url, string Content)? Hit, bool Denied)> TryFetchFileAsync(
        string url, AuthCredential credential, CancellationToken cancellationToken)
    {
        var (content, denied) = await TryGetAsync(httpClientFactory.CreateClient(HttpClientName), url, credential, cancellationToken);
        return (string.IsNullOrEmpty(content) ? null : (url, content), denied);
    }

    /// <summary>
    /// The first candidate with content, and the URL it came from, which the citation and the miss warning
    /// both need.
    /// </summary>
    private async Task<((string Url, string Content)? Hit, bool Denied)> TryFetchChangelogAsync(
        string owner,
        string repo,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(HttpClientName);

        var denied = false;

        foreach (var url in CandidateUrls(owner, repo))
        {
            var (content, candidateDenied) = await TryGetAsync(httpClient, url, credential, cancellationToken);
            denied |= candidateDenied;
            if (!string.IsNullOrEmpty(content))
                return ((url, content), denied);
        }

        return (null, denied);
    }

    /// <summary>
    /// The version's section in <paramref name="changelog"/>'s file as it was at tag <c>v{version}</c> or
    /// <c>{version}</c>, when the file on the default branch has dropped it.
    /// </summary>
    private async Task<VersionEnrichment?> ReadAtTagAsync(
        Changelog changelog, string version, SourceDescriptor source, CancellationToken cancellationToken)
    {
        if (!changelog.Text.StartsAfter(version))
            return null;

        foreach (var url in TagUrls(changelog.Url, version))
        {
            var section = await TryReadSectionAsync(url, version, source.Credential, cancellationToken);
            if (!string.IsNullOrEmpty(section))
                return SectionNotes(changelog, section, url, source.PackageId);
        }

        return null;
    }

    /// <summary>
    /// The version's section in the file at <paramref name="url"/>, or null. A temporary error is a miss: the
    /// default-branch file still serves the source's other versions.
    /// </summary>
    private async Task<string?> TryReadSectionAsync(
        string url, string version, AuthCredential credential, CancellationToken cancellationToken)
    {
        try
        {
            var (hit, denied) = await TryFetchFileAsync(url, credential, cancellationToken);
            if (denied)
                logger.LogDebug("Changelog {Url} at a tag answered 401/403.", url.ToCredentialSafeUrl());
            if (hit is not { } found)
                return null;

            return Parse(found.Url, found.Content).Text.SectionOf(version);
        }
        catch (TransientHttpRequestException ex)
        {
            logger.LogDebug(ex, "Changelog {Url} at a tag was rate-limited or hit a temporary error.", url.ToCredentialSafeUrl());
            ReadGaps.Report();
            return null;
        }
    }

    /// <summary>The default-branch file at each tag spelling.</summary>
    private static IEnumerable<string> TagUrls(string rawUrl, string version) =>
        TagSafeRegex().IsMatch(version) && DefaultBranchFile(rawUrl) is var (repository, path)
            ? new[] { $"v{version}", version }.Select(tag => repository.RawContentUrl($"{tag}/{path}"))
            : [];

    /// <summary>
    /// The repository and path of a raw file on <c>HEAD</c>, <c>main</c> or <c>master</c>, or null: any other branch
    /// name may hold a slash, so the path after it is not known.
    /// </summary>
    private static (GitHubRepo Repository, string Path)? DefaultBranchFile(string rawUrl) =>
        Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
        && uri.Host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.TrimStart('/').Split('/', 4) is [var owner, var repo, var branch, var path]
        && (branch == "HEAD" || FallbackBranches.Contains(branch, StringComparer.Ordinal))
            ? (new GitHubRepo(owner, repo), path)
            : null;

    /// <summary>
    /// Whether a raw file's folder is named after the package: <c>packages/cli</c> or <c>packages/org-cli</c> for
    /// <c>@org/cli</c>. Any other folder, such as <c>docs</c>, may hold the changelog of something else.
    /// </summary>
    private static bool IsInFolderOf(string? packageId, string rawUrl) =>
        packageId is not null
        && Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
        && uri.Host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.Trim('/').Split('/') is [_, _, _, .., var folder, _]
        && GitHubReleasesEnricher.PackageNames(packageId)
            .Append(packageId.TrimStart('@').Replace('/', '-'))
            .Contains(folder, StringComparer.OrdinalIgnoreCase);

    /// <summary>A version that is one plain path segment, since it comes from registry metadata.</summary>
    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.+_-]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagSafeRegex();

    private static IEnumerable<string> CandidateUrls(string owner, string repo)
    {
        var repository = new GitHubRepo(owner, repo);
        return ChangelogFileNames.All.Select(file => repository.RawContentUrl($"HEAD/{file}"))
            .Concat(FallbackBranches.Select(branch => repository.RawContentUrl($"{branch}/CHANGELOG.md")));
    }

    /// <summary>
    /// A candidate file's content, or null when unreadable, and whether that was a denial: a 401, or a 403 that
    /// is not a rate limit. The caller caches an absence but never a denial.
    /// </summary>
    private async Task<(string? Content, bool Denied)> TryGetAsync(
        HttpClient httpClient,
        string url,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var safeUrl = url.ToCredentialSafeUrl();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            credential.ApplyTo(request);
            request.WithMaxResponseBytes(MaxChangelogBytes);
            using var response = await httpClient.SendOrThrowOnWireFailureAsync(
                request, $"Changelog fetch for {safeUrl}", cancellationToken);

            if (IsPackageFile(url))
                response.ThrowIfTransient(NpmPackageChangelogLocator.HostName, safeUrl, timeProvider);
            else
                response.ThrowIfTransient(credential, logger, safeUrl, timeProvider);

            if (response.IsSuccessStatusCode)
                return (await response.Content.ReadAsStringAsync(cancellationToken), false);

            var denied = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
            return (null, denied);
        }
        catch (ResponseTooLargeException ex)
        {
            logger.LogWarning(ex, "Changelog file {Url} is over the size limit; skipping it.", safeUrl);
            return (null, false);
        }
    }
}
