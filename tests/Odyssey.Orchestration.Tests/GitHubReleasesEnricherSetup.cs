using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Enrichers.Tests;

internal static class GitHubReleasesEnricherSetup
{
    internal const string ListUrl = "releases?per_page=100";

    internal static SourceDescriptor MakeSource(
        string url = "https://github.com/owner/repo",
        AuthCredential? credential = null,
        string? packageId = null) =>
        new(ScanSourceType.GitHubReleases, url, credential ?? AuthCredential.None, packageId);

    /// <summary>The Debug lines that say why a version got no release notes.</summary>
    internal static IEnumerable<string> ReleaseMisses(CapturingLogger logger) =>
        logger.Debugs.Where(line => line.StartsWith("GitHub Releases at", StringComparison.Ordinal));

    internal static (GitHubReleasesEnricher Enricher, FakeHttpMessageHandler Handler) CreateEnricher()
    {
        var (enricher, handler, _) = CreateEnricherWithLogger();
        return (enricher, handler);
    }

    internal static (GitHubReleasesEnricher Enricher, FakeHttpMessageHandler Handler,
        CapturingLogger<GitHubReleasesEnricher> Logger) CreateEnricherWithLogger(TimeProvider? timeProvider = null)
    {
        var handler = new FakeHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var logger = new CapturingLogger<GitHubReleasesEnricher>();
        var clock = timeProvider ?? TimeProvider.System;
        var clients = new SingleClientHttpClientFactory(httpClient);
        var enricher = new GitHubReleasesEnricher(
            clients, new ReleasePageReader(clients, new CapturingLogger<ReleasePageReader>(), clock), logger, clock);
        return (enricher, handler, logger);
    }

    /// <summary>The paths of the releases looked up by their tag, in the order they were asked for.</summary>
    internal static IEnumerable<string> TagLookups(FakeHttpMessageHandler handler) =>
        handler.SentRequests.Select(request => request.RequestUri!.AbsolutePath).Where(path => path.Contains("/releases/tags/"));

    internal static ConcurrentBag<Activity> ListenForEnricherActivities()
    {
        var activities = new ConcurrentBag<Activity>();
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(listener);
        return activities;
    }

    /// <summary>
    /// A page GitHub filled to the maximum, so more releases exist beyond it: the only shape worth a direct
    /// tag lookup.
    /// </summary>
    internal static string MakeFullReleaseListJson() =>
        MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"9.{i}.0")]);

    internal static string MakeReleaseListJson(params string[] tagNames) =>
        JsonSerializer.Serialize(tagNames.Select(tag => MakeRelease(tag)).ToArray());

    internal static readonly DateTime PublishedAt = new(2026, 09, 08, 12, 0, 0, DateTimeKind.Utc);

    internal static string MakeDatedReleaseListJson(params (string TagName, DateTime PublishedAt)[] releases) =>
        JsonSerializer.Serialize(releases.Select(release => MakeRelease(release.TagName, publishedAt: release.PublishedAt)).ToArray());

    internal static object MakeRelease(string tagName, string? body = null, bool draft = false, DateTime? publishedAt = null, bool prerelease = false) =>
        new
        {
            tag_name = tagName,
            name = tagName,
            body = body ?? $"Notes for {tagName}",
            prerelease,
            draft,
            published_at = publishedAt ?? DateTime.UtcNow,
            html_url = $"https://github.com/owner/repo/releases/tag/{tagName}"
        };
}
