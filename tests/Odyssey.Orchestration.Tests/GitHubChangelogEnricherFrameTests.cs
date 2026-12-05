using System.Diagnostics;
using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Enrichers.Tests.Fakes;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

/// <summary>
/// What every lookup reports around the read: its span and tags, and how each way it ends sets the span and logs.
/// The listener hears every test's spans, so each test asks for a version no other test uses.
/// </summary>
public sealed class GitHubChangelogEnricherFrameTests
{
    private static Activity SpanFor(IEnumerable<Activity> activities, string version) =>
        activities.Single(activity => activity.GetTagItem("version") as string == version);

    [Test]
    public async Task EnrichVersionAsync_EmitsItsSpanTaggedWithTheSourceAndVersion()
    {
        const string version = "2.0.0-frame-span";
        var activities = GitHubReleasesEnricherSetup.ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", $"## {version}\n- A change.\n");

        await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        var span = SpanFor(activities, version);
        await Assert.That(span.OperationName).IsEqualTo("odyssey.enricher.changelog");
        await Assert.That(span.GetTagItem("source.url")).IsEqualTo(RepoUrl);
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Ok);
    }

    [Test]
    public async Task EnrichVersionAsync_Transient_FailsTheSpanWithoutAMissAndLogsTheDetailAtDebug()
    {
        const string version = "2.0.0-frame-transient";
        var activities = GitHubReleasesEnricherSetup.ListenForEnricherActivities();
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.TooManyRequests, string.Empty);

        var transient = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        var span = SpanFor(activities, version);
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        await Assert.That(span.StatusDescription).IsEqualTo(transient!.Message);
        await Assert.That(span.GetTagItem("enrichment.miss")).IsNull();
        await Assert.That(logger.Debugs).Contains(
            $"Changelog lookup for owner/repo version {version} was rate-limited or hit a temporary error");
    }

    [Test]
    public async Task EnrichVersionAsync_TerminalFailure_FailsTheSpanWithItsMessage()
    {
        const string version = "2.0.0-frame-terminal";
        var activities = GitHubReleasesEnricherSetup.ListenForEnricherActivities();
        var enricher = CreateEnricherWith(new ThrowingHttpMessageHandler(() => new InvalidOperationException("unexpected")));

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None))
            .ThrowsExactly<InvalidOperationException>();

        var span = SpanFor(activities, version);
        await Assert.That(span.GetTagItem("enrichment.miss")).IsEqualTo("unreachable");
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        await Assert.That(span.StatusDescription).IsEqualTo("unexpected");
    }

    [Test]
    public async Task EnrichVersionAsync_CallerCancels_LeavesTheSpanUntouched()
    {
        const string version = "2.0.0-frame-cancel";
        var activities = GitHubReleasesEnricherSetup.ListenForEnricherActivities();
        var (enricher, _) = CreateEnricher();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), version, null, cts.Token))
            .Throws<OperationCanceledException>();

        var span = SpanFor(activities, version);
        await Assert.That(span.GetTagItem("enrichment.miss")).IsNull();
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Unset);
    }

    [Test]
    public async Task EnrichVersionAsync_SourceOfAnotherType_ReturnsNullWithoutASpan()
    {
        const string version = "2.0.0-frame-type";
        var activities = GitHubReleasesEnricherSetup.ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();

        var result = await enricher.EnrichVersionAsync(
            MakeSource(ScanSourceType.Rss), version, null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests).IsEmpty();
        await Assert.That(activities.Any(activity => activity.GetTagItem("version") as string == version)).IsFalse();
    }
}
