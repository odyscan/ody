using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;
using static Odyssey.Orchestration.Scanning.Tests.IntegrationScannerServiceSetup;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationScannerServiceSourceOutcomeTests
{
    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerServiceSourceOutcomeTests()
    {
        _scanner = _registrations.CreateScanner();
    }

    [Test]
    public async Task ScanAsync_WhenAnEnricherFailsEveryVersion_ReportsItsLastFailure()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("first"));
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("last"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes[ChangelogSourceId]?.Message).IsEqualTo("last");
    }

    [Test]
    public async Task ScanAsync_WhenAnEnricherAnswersForOneVersion_ReportsItAnswered()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns((VersionEnrichment?)null);
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("gone"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes.ContainsKey(ChangelogSourceId)).IsTrue();
        await Assert.That(result.SourceOutcomes[ChangelogSourceId]).IsNull();
    }

    [Test]
    public async Task ScanAsync_WhenAnEnricherKeepsFailingTransiently_ReportsTheRetryFailure()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("bad gateway"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes[ChangelogSourceId]?.Message).IsEqualTo("bad gateway");
    }

    [Test]
    public async Task ScanAsync_WhenAnEnricherOnlyEverSaysComeBackLater_ReportsNothingForIt()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException(
                "rate-limited", retryAfter: DateTimeOffset.UtcNow.AddMinutes(30)));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes.ContainsKey(ChangelogSourceId)).IsFalse()
            .Because("a retry hint is most often a quota we spent, which is no fault of the source");
    }

    [Test]
    public async Task ScanAsync_WhenTheRetrySaysComeBackLater_ReportsNothingAndStopsAsking()
    {
        var attempts = 0;
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns<Task<VersionEnrichment?>>(_ => ++attempts == 1
                ? throw new TransientHttpRequestException("bad gateway")
                : throw new TransientHttpRequestException(
                    "rate-limited", retryAfter: DateTimeOffset.UtcNow.AddMinutes(30)));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes.ContainsKey(ChangelogSourceId)).IsFalse()
            .Because("after a 502, a 429 on the retry still points at the quota, not the source");
        await Assert.That(attempts).IsEqualTo(2);
    }

    [Test]
    public async Task ScanAsync_WhenAnEnricherFailsThenAnswers_ReportsItAnswered()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("blip"));
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns((VersionEnrichment?)null);

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes.ContainsKey(ChangelogSourceId)).IsTrue();
        await Assert.That(result.SourceOutcomes[ChangelogSourceId]).IsNull();
    }

    [Test]
    public async Task ScanAsync_ASourceBothPolledAndEnriched_IsJudgedByItsDetector()
    {
        var feedId = Guid.NewGuid();
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection([new VersionInfo("1.2.0", null)], Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("notes unreadable"));
        _registrations.AddEnricher(ScanSourceType.NuGet, enricher);
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0",
        [
            new ConfiguredSource(
                ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json",
                Ecosystem: NuGetEcosystem.Key, SourceId: feedId) { Credential = AuthCredential.None },
        ]);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.SourceOutcomes.ContainsKey(feedId)).IsTrue();
        await Assert.That(result.SourceOutcomes[feedId]).IsNull()
            .Because("the detector answering says the feed is up, and the enricher failing on the notes does not take that back");
    }

    [Test]
    public async Task ScanAsync_WhenNoVersionIsNew_ReportsNothingForAnEnrichmentSource()
    {
        var enricher = Substitute.For<IVersionEnricher>();

        var result = await _scanner.ScanAsync(ScanWith(enricher), CancellationToken.None);

        await Assert.That(result.SourceOutcomes.ContainsKey(ChangelogSourceId)).IsFalse();
    }

    private ScanRequest ScanWith(IVersionEnricher enricher, params VersionInfo[] detectedVersions) =>
        IntegrationScannerServiceSetup.ScanWith(_registrations, enricher, detectedVersions);

    private ScanRequest TwoVersionScanWith(IVersionEnricher enricher) =>
        IntegrationScannerServiceSetup.TwoVersionScanWith(_registrations, enricher);
}
