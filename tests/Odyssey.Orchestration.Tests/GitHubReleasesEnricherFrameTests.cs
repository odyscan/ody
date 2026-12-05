using System.Diagnostics;
using System.Net;
using Odyssey.Abstractions.Scanner;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

/// <summary>
/// What every lookup reports around the read: its span and tags, and how each way it ends sets the span and logs.
/// The listener hears every test's spans, so each test asks for a version no other test uses.
/// </summary>
public sealed class GitHubReleasesEnricherFrameTests
{
    private static Activity SpanFor(IEnumerable<Activity> activities, string version) =>
        activities.Single(activity => activity.GetTagItem("version") as string == version);

    [Test]
    public async Task EnrichVersionAsync_EmitsItsSpanTaggedWithTheSourceAndVersion()
    {
        const string version = "1.0.0-frame-span";
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(version));

        await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        var span = SpanFor(activities, version);
        await Assert.That(span.OperationName).IsEqualTo("odyssey.enricher.github_releases");
        await Assert.That(span.GetTagItem("source.url")).IsEqualTo("https://github.com/owner/repo");
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Ok);
    }

    [Test]
    public async Task EnrichVersionAsync_Transient_FailsTheSpanWithoutAMissAndLogsTheDetailAtDebug()
    {
        const string version = "1.0.0-frame-transient";
        var activities = ListenForEnricherActivities();
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, HttpStatusCode.TooManyRequests, string.Empty);

        var transient = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        var span = SpanFor(activities, version);
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        await Assert.That(span.StatusDescription).IsEqualTo(transient!.Message);
        await Assert.That(span.GetTagItem("enrichment.miss")).IsNull();
        await Assert.That(logger.Debugs).Contains(
            $"GitHub Releases lookup for owner/repo version {version} was rate-limited or hit a temporary error");
    }

    [Test]
    public async Task EnrichVersionAsync_MalformedListJson_TagsTheSpanUnreachableWithTheParseError()
    {
        const string version = "1.0.0-frame-json";
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, "{ not json");

        var failure = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None))
            .ThrowsExactly<InvalidDataException>();

        var span = SpanFor(activities, version);
        await Assert.That(failure!.Message).IsEqualTo("GitHub Releases for owner/repo did not return a release list.");
        await Assert.That(span.GetTagItem("enrichment.miss")).IsEqualTo("unreachable");
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        await Assert.That(span.StatusDescription).IsEqualTo(failure.InnerException!.Message);
    }

    [Test]
    public async Task EnrichVersionAsync_TerminalFailure_FailsTheSpanWithItsMessage()
    {
        const string version = "1.0.0-frame-terminal";
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.ThrowFor(ListUrl, new InvalidOperationException("unexpected"));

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
        const string version = "1.0.0-frame-cancel";
        var activities = ListenForEnricherActivities();
        var (enricher, _) = CreateEnricher();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await enricher.EnrichVersionAsync(MakeSource(), version, null, cts.Token))
            .Throws<OperationCanceledException>();

        var span = SpanFor(activities, version);
        await Assert.That(span.GetTagItem("enrichment.miss")).IsNull();
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Unset);
    }
}
