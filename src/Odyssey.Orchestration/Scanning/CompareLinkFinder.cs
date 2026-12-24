using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Orchestration.Scanning.Probers;

namespace Odyssey.Orchestration.Scanning;

/// <inheritdoc />
internal sealed partial class CompareLinkFinder(
    GitHubReleasesEnricher releases,
    VersionSourceFactory sourceFactory,
    IHttpClientFactory httpClientFactory,
    ILogger<CompareLinkFinder> logger) : ICompareLinkFinder
{
    /// <summary>.NET's release notes: its tags are .NET versions, but no package is built there.</summary>
    private const string DotnetReleaseNotesRepository = "dotnet/core";

    /// <inheritdoc />
    public async Task<CompareLink> FindAsync(
        IReadOnlyList<ConfiguredSource> sources, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        var search = new Search(sources, logger, cancellationToken);
        foreach (var (repo, source) in RepositoriesOf(sources, fromVersion, toVersion))
        {
            var from = await FindRefAsync(search, source, fromVersion);
            var to = from is null ? null : await FindRefAsync(search, source, toVersion);
            if (from is null || to is null || from.Name == to.Name)
                continue;

            var url = VersionEnrichment.Linkable($"{repo.Url}/compare/{Escaped(from.Name)}...{Escaped(to.Name)}");
            if ((from.IsTag && to.IsTag) || await search.TryAsync(token => ExistsAsync(url, token)))
                return new CompareLink(url, CouldNotLook: false);
        }

        return search.AnyFailed ? CompareLink.NotLookedUp : CompareLink.None;
    }

    /// <summary>Each GitHub repository that covers both versions, by its releases source when it has one.</summary>
    private static IEnumerable<(GitHubRepo Repo, SourceDescriptor Source)> RepositoriesOf(
        IReadOnlyList<ConfiguredSource> sources, string fromVersion, string toVersion) =>
        sources
            .Where(s => s.Type is ScanSourceType.GitHubReleases or ScanSourceType.Changelog)
            .Where(s => s.AppliesTo(fromVersion) && s.AppliesTo(toVersion))
            .OrderBy(s => s.Type == ScanSourceType.GitHubReleases ? 0 : 1)
            .Select(s => (Repo: GitHubRepo.Parse(s.Url), Source: s.ToEnricherDescriptor()))
            .Where(s => s.Repo is not null && !s.Repo.FullName.Equals(DotnetReleaseNotesRepository, StringComparison.OrdinalIgnoreCase))
            .Select(s => (Repo: s.Repo!, s.Source))
            .DistinctBy(s => s.Repo.FullName, StringComparer.OrdinalIgnoreCase);

    private async Task<GitRef?> FindRefAsync(Search search, SourceDescriptor source, string version)
    {
        if (await search.TryAsync(token => releases.FindTagAsync(source, version, token)) is { } tag)
            return new GitRef(tag, IsTag: true);

        if (!search.Commits.TryGetValue(version, out var commit))
            search.Commits[version] = commit = await search.TryAsync(token => ReadCommitAsync(search.Sources, version, token));
        if (commit is not null)
            return new GitRef(commit, IsTag: false);

        return await search.TryAsync(token => releases.FindTagWithoutZeroAsync(source, version, token)) is { } withoutZero
            ? new GitRef(withoutZero, IsTag: true)
            : null;
    }

    private async Task<string?> ReadCommitAsync(
        IReadOnlyList<ConfiguredSource> sources, string version, CancellationToken cancellationToken)
    {
        foreach (var registry in sources.Where(s => s.IsRegistrySource))
        {
            if (sourceFactory.GetCommitReader(registry.Type) is { } reader
                && await reader.ReadCommitAsync(registry.ToDetectorDescriptor(), version, cancellationToken) is { } commit
                && CommitRegex().IsMatch(commit))
            {
                return commit;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether GitHub has both ends. A recorded commit may be from a private copy of the repository, and GitHub then
    /// answers 404. A 500 or 502 is a comparison too large for it to draw, so both ends are there.
    /// </summary>
    private async Task<bool> ExistsAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, url);
        using var response = await httpClientFactory.CreateClient(EnrichmentSourceProber.HttpClientName)
            .SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return false;

        if (response.StatusCode is not (HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway))
            response.EnsureSuccessStatusCode();
        return true;
    }

    private static string Escaped(string name) => string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

    [GeneratedRegex(@"^[0-9a-fA-F]{40}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CommitRegex();

    private sealed record GitRef(string Name, bool IsTag);

    /// <summary>One search's lookups: a failed one leaves the rest to be tried, and is remembered.</summary>
    private sealed class Search(IReadOnlyList<ConfiguredSource> sources, ILogger logger, CancellationToken cancellationToken)
    {
        public IReadOnlyList<ConfiguredSource> Sources => sources;

        /// <summary>The commit the registry records per version, which is the same for every repository.</summary>
        public Dictionary<string, string?> Commits { get; } = new(StringComparer.Ordinal);

        public bool AnyFailed { get; private set; }

        /// <summary>What <paramref name="lookup"/> finds, or the default when it fails.</summary>
        public async Task<T?> TryAsync<T>(Func<CancellationToken, Task<T?>> lookup)
        {
            try
            {
                return await lookup(cancellationToken);
            }
            catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
            {
                logger.LogDebug(ex, "A lookup for a compare link failed");
                AnyFailed = true;
                return default;
            }
        }
    }
}
