using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherPackageFileTests
{
    private const string PackageFile = "https://cdn.jsdelivr.net/npm/rxjs@7.8.2/CHANGELOG.md";

    [Test]
    public async Task EnrichVersionAsync_ChangelogInsideAPublishedPackage_ReadsThatFile()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(PackageFile, BuildChangelog("7.8.2", "- Package change"));

        var result = await enricher.EnrichVersionAsync(MakeSource(url: PackageFile), "7.8.2", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("Package change");
        await Assert.That(result.Url).IsEqualTo(PackageFile);
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri)).IsEquivalentTo([PackageFile]);
    }

    [Test]
    public async Task EnrichVersionAsync_PackageFile_IsNotCached()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(PackageFile, BuildChangelog("7.8.2", "- Package change"));

        await enricher.EnrichVersionAsync(MakeSource(url: PackageFile), "7.8.2", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(MakeSource(url: PackageFile), "7.8.2", null, CancellationToken.None);

        await Assert.That(handler.SentRequests).Count().IsEqualTo(2)
            .Because("each version's file is read once, so caching it only pushes out repository changelogs");
    }

    [Test]
    public async Task EnrichVersionAsync_JsDelivrLimitsTheRate_IsNotReportedAsGitHub()
    {
        using var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.GitHubEnrichmentRateLimits);
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(PackageFile, HttpStatusCode.TooManyRequests, string.Empty);

        var failure = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(url: PackageFile), "7.8.2", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        await Assert.That(failure!.Message).StartsWith("jsDelivr answered 429");
        await Assert.That(logger.Warnings).IsEmpty().Because("a GitHub token would not help");
        await Assert.That(outcomes).IsEmpty();
    }

    [Test]
    [Arguments("https://cdn.jsdelivr.net/gh/owner/repo/CHANGELOG.md")]
    [Arguments("https://example.com/npm/rxjs@7.8.2/CHANGELOG.md")]
    public async Task EnrichVersionAsync_OtherHostOrRoute_ReadsNothing(string url)
    {
        var (enricher, handler) = CreateEnricher();

        var result = await enricher.EnrichVersionAsync(MakeSource(url: url), "7.8.2", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests).IsEmpty();
    }
}
