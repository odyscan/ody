using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubChangelogEnricher
{
    private static readonly string[] FallbackBranches = ["main", "master"];

    /// <summary>
    /// Cap for a changelog fetch. The whole file is fetched, so it must fit a long-lived project's
    /// changelog; Angular's is close to a megabyte.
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
        || ChangelogFileNames.All.Contains(name, StringComparer.Ordinal);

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
