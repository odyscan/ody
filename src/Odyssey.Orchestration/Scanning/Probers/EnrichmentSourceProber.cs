using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.GitHubTokens;

namespace Odyssey.Orchestration.Scanning.Probers;

/// <summary>
/// Turns the candidate URLs in an <see cref="EnrichmentHint"/> into enrichment sources: a GitHub repository gives
/// Releases and a changelog probe, any other page is searched for an RSS feed. When none names a repository, one
/// that the most trusted page redirects to is used. Candidates are untrusted, so they are deduplicated and capped. With
/// <paramref name="gitHubToken"/>, a changelog is found by listing its folder instead of guessing names.
/// </summary>
internal sealed partial class EnrichmentSourceProber(
    IHttpClientFactory httpClientFactory,
    IOptions<EnrichmentProberOptions> options,
    ILogger<EnrichmentSourceProber> logger,
    IPublicAddressGuard addressGuard,
    Tenancy tenancy,
    AmbientGitHubTokenReader? gitHubToken) : IEnrichmentSourceProber
{
    internal const string HttpClientName = "EnrichmentProber";

    private readonly ScreeningLevel _screeningLevel = HostNamedBy.Feed.ScreeningUnder(tenancy);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<DiscoveredEnrichmentSource>> ProbeAsync(
        EnrichmentHint hint,
        CancellationToken cancellationToken = default)
    {
        var opts = options.Value;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(opts.TotalTimeoutMs);
        var ct = cts.Token;

        var (gitHubRepos, pageUrls) = ClassifyCandidates(hint);

        gitHubRepos = ApplyBudget(OnePerRepository(gitHubRepos), opts.MaxGitHubRepos, "GitHub repos");
        pageUrls = ApplyBudget(pageUrls, opts.MaxPageProbes, "page URLs");

        RepoTarget[] resolved;
        try
        {
            resolved = await Task.WhenAll(gitHubRepos.Select(target => ResolveAsync(target, ct)));
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            throw new TransientHttpRequestException("Repository names could not be resolved.", ex);
        }

        gitHubRepos = WithPreviousRepositories(gitHubRepos, resolved);

        List<Task<ProbeOutcome>> probeTasks =
        [
            .. gitHubRepos.SelectMany(target => ProbeRepository(target, ct)),
            .. pageUrls.Select(url => ProbePageAsync(url, ct)),
        ];

        OperationCanceledException? timedOut = null;
        try
        {
            var outcomes = await Task.WhenAll(probeTasks);
            var mostTrustedLinkLedTo = gitHubRepos.Count == 0 ? outcomes.FirstOrDefault()?.RedirectedTo : null;
            if (mostTrustedLinkLedTo is not null && outcomes.All(o => o.Failure is null))
            {
                probeTasks.AddRange(ProbeRepository(mostTrustedLinkLedTo, ct));
                await Task.WhenAll(probeTasks);
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            timedOut = ex;
        }

        var failures = probeTasks
            .Select(t => t.IsCompletedSuccessfully ? t.Result.Failure : timedOut)
            .OfType<Exception>()
            .ToList();
        if (failures.Count > 0)
        {
            throw new TransientHttpRequestException(
                $"{failures.Count} of {probeTasks.Count} enrichment source probes got no answer.",
                RateLimitsOrFirst(failures));
        }

        return probeTasks
            .Select(t => t.Result.Source)
            .OfType<DiscoveredEnrichmentSource>()
            .DistinctBy(s => (s.Type, s.Url))
            .OrderBy(s => SourceTypeRank(s.Type))
            .ToList();
    }

    /// <summary>
    /// Splits candidates into GitHub repositories and other pages, in authority order (repository first).
    /// Pages are deduplicated here; repositories later, by <see cref="OnePerRepository"/>.
    /// </summary>
    private static (List<RepoTarget> GitHubRepos, List<string> PageUrls) ClassifyCandidates(EnrichmentHint hint)
    {
        var gitHubRepos = new List<RepoTarget>();
        var pageUrls = new List<string>();
        var seenPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in hint.Candidates.OrderBy(c => KindRank(c.Kind)))
        {
            var url = candidate.Url;
            if (string.IsNullOrWhiteSpace(url)) continue;

            if (GitHubRepo.Parse(url) is (var owner, var repo))
                gitHubRepos.Add(new RepoTarget(owner, repo, GitHubUrl.TreeFolder(url), candidate.Start));
            else if (seenPages.Add(url))
                pageUrls.Add(url);
        }

        return (gitHubRepos, pageUrls);
    }

    /// <summary>Every host that rate-limited a probe, so the caller can name each; otherwise the first failure.</summary>
    private static Exception RateLimitsOrFirst(List<Exception> failures)
    {
        var limits = failures.OfType<HostRateLimitedException>()
            .DistinctBy(f => f.Host, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return limits switch
        {
            [] => failures[0],
            [var only] => only,
            _ => new AggregateException(limits),
        };
    }

    private static bool IsTransient(Exception ex, CancellationToken callerToken) =>
        IsRetryable(ex) || ex is OperationCanceledException && !callerToken.IsCancellationRequested;

    private IEnumerable<Task<ProbeOutcome>> ProbeRepository(RepoTarget target, CancellationToken ct) =>
        [Task.FromResult(new ProbeOutcome(GitHubReleasesSource(target))), .. ProbeChangelogs(target, ct)];

    private static DiscoveredEnrichmentSource GitHubReleasesSource(RepoTarget target) =>
        new(
            Type: ScanSourceType.GitHubReleases,
            Url: $"https://api.github.com/repos/{target.Owner}/{target.Repo}/releases",
            Name: "GitHub Releases",
            Description: "Release notes published via GitHub Releases",
            IsVerified: false)
        {
            FirstVersion = target.FirstVersion,
            EndVersion = target.EndVersion,
        };

    private static readonly ScanSourceType[] SourceTypeOrder =
        [ScanSourceType.GitHubReleases, ScanSourceType.Changelog, ScanSourceType.Rss];

    private static int SourceTypeRank(ScanSourceType type) =>
        Array.IndexOf(SourceTypeOrder, type) is >= 0 and var rank ? rank : SourceTypeOrder.Length;

    /// <summary>
    /// The <paramref name="resolved"/> targets, each repository once, with the ones they moved from. Such a repository
    /// ends at the move, even when a homepage still names it, but not when it is one of those the newest version has a
    /// start for: then an old name of it was taken for another repository.
    /// </summary>
    private static List<RepoTarget> WithPreviousRepositories(List<RepoTarget> named, RepoTarget[] resolved)
    {
        var current = OnePerRepository(resolved);
        var movedTo = resolved.Where((_, i) => named[i].Start is not null).ToList();
        var previous = OnePerRepository(resolved.Select(t => t.Previous).OfType<RepoTarget>())
            .Where(p => !movedTo.Any(p.IsSameRepositoryAs))
            .Select(p => p.Folder.Length > 0 ? p : p with { Folder = current.Find(p.IsSameRepositoryAs)?.Folder ?? string.Empty })
            .ToList();
        return
        [
            .. current.Where(t => !previous.Any(t.IsSameRepositoryAs)),
            .. previous.Where(t => !t.IsGone),
        ];
    }

    /// <summary>
    /// The target by its current name, with the repository it moved from. When that one is this repository under an
    /// older name, the target takes over its start.
    /// </summary>
    private async Task<RepoTarget> ResolveAsync(RepoTarget target, CancellationToken ct)
    {
        var resolved = await ResolveRenameAsync(target, ct);
        if (resolved.Start?.PreviousRepositoryUrl is not { } previousUrl || GitHubRepo.Parse(previousUrl) is not (var owner, var repo))
            return resolved;

        var previous = await ResolveAsync(
            new RepoTarget(owner, repo, GitHubUrl.TreeFolder(previousUrl), resolved.Start.PreviousStart), ct);
        return previous.IsSameRepositoryAs(resolved)
            ? resolved with { Start = previous.Start, Previous = previous.Previous }
            : resolved with { Previous = previous with { EndVersion = resolved.FirstVersion } };
    }

    /// <summary>
    /// The target under the name its repository page redirects to; the page costs no API quota. Throws when the
    /// answer could still hide a rename, so a name is never stored unchecked.
    /// </summary>
    private async Task<RepoTarget> ResolveRenameAsync(RepoTarget target, CancellationToken ct)
    {
        var url = new GitHubRepo(target.Owner, target.Repo).Url;
        try
        {
            using var timeout = PerProbeTimeout(ct);
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, timeout.Token);

            if (response.IsSuccessStatusCode
                && response.RequestMessage?.RequestUri is { Host: "github.com", Segments.Length: 3 } final
                && GitHubRepo.Parse(final.AbsoluteUri) is (var owner, var repo))
            {
                var renamed = target with { Owner = owner, Repo = repo };
                if (!renamed.IsSameRepositoryAs(target))
                {
                    logger.LogInformation(
                        "Repository {Old} is now {New}", url.ToCredentialSafeUrl(), final.AbsoluteUri.ToCredentialSafeUrl());
                }

                return renamed;
            }

            if (MayHideRename(response.StatusCode))
                throw new HttpRequestException($"Repository page '{url}' answered {(int)response.StatusCode}", null, response.StatusCode);

            return target with { IsGone = response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone };
        }
        catch (Exception ex) when (ex.IsPublicAddressRefusal())
        {
            logger.LogWarning(ex, "Refusing repository page probe for '{Url}': the address is not public", url);
            return target;
        }
        catch (Exception ex) when (!IsRetryable(ex) && ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Repository page probe failed for '{Url}'", url);
            return target;
        }
    }

    private sealed record RepoTarget(string Owner, string Repo, string Folder, SourceStart? Start)
    {
        public string? FirstVersion => Start?.FirstVersion;

        /// <summary>The version from which the package names another repository, or null when it still names this one.</summary>
        public string? EndVersion { get; init; }

        /// <summary>The repository the package moved from, or null when it names none.</summary>
        public RepoTarget? Previous { get; init; }

        /// <summary>Whether GitHub says there is no such repository, or none the public can see.</summary>
        public bool IsGone { get; init; }

        public bool IsSameRepositoryAs(RepoTarget other) => FullName.Equals(other.FullName, StringComparison.OrdinalIgnoreCase);

        public string FullName => $"{Owner}/{Repo}";
    }

    /// <summary>Lower ranks survive the probe cap.</summary>
    private static int KindRank(UrlKind kind) => kind switch
    {
        UrlKind.Repository => 0,
        UrlKind.Project => 1,
        UrlKind.Homepage => 2,
        UrlKind.Documentation => 3,
        UrlKind.Company => 4,
        _ => 5,
    };

    /// <summary>One target per repository, keeping a package folder any of its URLs names, for its changelog.</summary>
    private static List<RepoTarget> OnePerRepository(IEnumerable<RepoTarget> targets) =>
        targets
            .GroupBy(t => t.FullName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.FirstOrDefault(t => t.Folder.Length > 0, g.First()))
            .ToList();

    private List<T> ApplyBudget<T>(List<T> targets, int cap, string label)
    {
        if (targets.Count <= cap)
            return targets;

        logger.LogWarning(
            "Found {Total} distinct {Label}, over the limit of {Cap}; probing the {Cap} most trusted by URL kind and dropping {Dropped}.",
            targets.Count, label, cap, cap, targets.Count - cap);

        return targets.GetRange(0, cap);
    }
}
