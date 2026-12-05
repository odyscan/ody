using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationScannerServiceEnrichmentTests
{
    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerServiceEnrichmentTests()
    {
        _scanner = _registrations.CreateScanner();
    }

    [Test]
    public async Task ScanAsync_WithNuGetAndChangelog_ReturnsVersionDeltasWithChangelogSources()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "- Added batch operations", "https://..."));
        var request = ScanWith(enricher,
            new VersionInfo("1.1.0", new DateTime(2024, 01, 10, 0, 0, 0, DateTimeKind.Utc), IsRestatementCandidate: true),
            new VersionInfo("1.2.0", new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc)),
            new VersionInfo("1.3.0", new DateTime(2024, 01, 20, 0, 0, 0, DateTimeKind.Utc)));

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString))
            .IsEquivalentTo(["1.2.0", "1.3.0"], TUnit.Assertions.Enums.CollectionOrdering.Matching);

        var version120 = result.Versions[0];
        await Assert.That(version120.ReleaseDate).IsEqualTo(new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc));
        await Assert.That(version120.Enrichments).IsNotNull();
        await Assert.That(version120.Enrichments.Count).IsGreaterThan(0);
        await Assert.That(version120.Enrichments[0].Text).Contains("batch operations");

        await Assert.That(result.Versions[1].ReleaseDate).IsEqualTo(new DateTime(2024, 01, 20, 0, 0, 0, DateTimeKind.Utc));
    }

    [Test]
    public async Task ScanAsync_WhenEnricherTransient_KeepsScanningWithEmptyNotes()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("GitHub rate-limited"));
        var request = ScanWith(enricher, new VersionInfo("1.2.0", new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc)));

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(1);
        var version = result.Versions[0];
        await Assert.That(version.VersionString).IsEqualTo("1.2.0");
        await Assert.That(version.Enrichments).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_WhenTheRetryHintIsInTheFuture_SkipsSourceForRemainingVersions()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException(
                "GitHub rate-limited", retryAfter: DateTimeOffset.UtcNow.AddMinutes(30)));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(2);
        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 0)).IsTrue();
        _ = enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_AsksTheEnricherWithTheVersionsPublishDate()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var publishedAt = new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc);

        await _scanner.ScanAsync(ScanWith(enricher, new VersionInfo("1.2.0", publishedAt)), CancellationToken.None);

        var arguments = enricher.ReceivedCalls().Single().GetArguments();
        await Assert.That(arguments[1]).IsEqualTo("1.2.0");
        await Assert.That(arguments[2]).IsEqualTo(publishedAt)
            .Because("a tag match is bounded by the registry's publish date");
    }

    [Test]
    public async Task ScanAsync_WhenATransientHasNoRetryHint_StillEnrichesTheNextVersion()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("bad gateway"));
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "1.3.0 notes"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        var later = result.Versions.Single(v => v.VersionString == "1.3.0");
        await Assert.That(later.Enrichments.Count).IsEqualTo(1)
            .Because("a 5xx, a timeout or a reset connection clears in seconds, so one bad response must not park the source");
    }

    [Test]
    public async Task ScanAsync_WhenATransientClearsOnTheRetry_TheVersionKeepsItsNotes()
    {
        var attempts = 0;
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++attempts == 1
                ? throw new TransientHttpRequestException("bad gateway")
                : Task.FromResult<VersionEnrichment?>(new VersionEnrichment(ScanSourceType.Changelog, "1.2.0 notes")));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        var first = result.Versions.Single(v => v.VersionString == "1.2.0");
        await Assert.That(first.Enrichments.Count).IsEqualTo(1);
        await Assert.That(attempts).IsEqualTo(2);
    }

    [Test]
    public async Task ScanAsync_WhenATransientKeepsFailing_RetriesItOnlyOnce()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("bad gateway"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        const int versionsAttempted = 2;
        const int attemptsPerVersion = 2;
        await Assert.That(result.Versions.Count).IsEqualTo(2);
        await Assert.That(enricher.ReceivedCalls()).Count().IsEqualTo(versionsAttempted * attemptsPerVersion)
            .Because("one retry, not a loop, so a struggling source cannot make the scan endless");
    }

    [Test]
    public async Task ScanAsync_WhenASourceKeepsFailing_StopsAskingItAfterTheSecondVersion()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("bad gateway"));

        var result = await _scanner.ScanAsync(ThreeVersionScanWith(enricher), CancellationToken.None);

        const int versionsAttempted = 2;
        const int attemptsPerVersion = 2;
        await Assert.That(result.Versions.Count).IsEqualTo(3);
        await Assert.That(enricher.ReceivedCalls()).Count().IsEqualTo(versionsAttempted * attemptsPerVersion)
            .Because("without parking, a dead source costs two requests on every version and can earn a secondary rate limit");
    }

    [Test]
    public async Task ScanAsync_WhenASourceKeepsFailingHard_StopsAskingItAfterTheSecondVersion()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ResponseTooLargeException("https://api.github.com/repos/o/r/releases", 16, 17));

        var result = await _scanner.ScanAsync(ThreeVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(3);
        await Assert.That(enricher.ReceivedCalls()).Count().IsEqualTo(2)
            .Because("an oversized release list is the same size for every version, so each one would download up to the cap again");
    }

    [Test]
    public async Task ScanAsync_WhenAFailedRetryIsFollowedByAHardFailure_StopsAskingTheSource()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("bad gateway"));
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ResponseTooLargeException("https://api.github.com/repos/o/r/releases", 16, 17));

        _ = await _scanner.ScanAsync(ThreeVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(enricher.ReceivedCalls().Select(call => (string)call.GetArguments()[1]!)).DoesNotContain("1.4.0")
            .Because("one counter covers both kinds of failure, so a failed retry then a hard failure is as dead as either twice");
    }

    [Test]
    public async Task ScanAsync_WhenTheRetryThrowsSomethingOtherThanATransient_StillCompletesTheScan()
    {
        var attempts = 0;
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns<Task<VersionEnrichment?>>(_ => ++attempts == 1
                ? throw new TransientHttpRequestException("bad gateway")
                : throw new InvalidOperationException("malformed release payload"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(2);
        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 0)).IsTrue();
    }

    [Test]
    public async Task ScanAsync_WhenTheRetryFails_SaysSoRatherThanSwallowingIt()
    {
        var logger = new CapturingLogger<IntegrationScannerService>();
        var scanner = _registrations.CreateScanner(logger);
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("bad gateway"));

        _ = await scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(logger.Warnings.Any(w => w.Contains("retrying once"))).IsTrue();
        await Assert.That(logger.Warnings.Any(w => w.Contains("failed on 2 versions"))).IsTrue()
            .Because("the user was told a retry was coming, so they must also be told how it ended");
    }

    [Test]
    public async Task ScanAsync_WhenTheScanIsCancelled_DoesNotSpendARetryOnTheWayOut()
    {
        using var cancellation = new CancellationTokenSource();
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns<Task<VersionEnrichment?>>(_ =>
            {
                cancellation.Cancel();
                throw new TransientHttpRequestException("bad gateway");
            });

        try
        {
            _ = await _scanner.ScanAsync(TwoVersionScanWith(enricher), cancellation.Token);
        }
        catch (Exception)
        {
        }

        await Assert.That(enricher.ReceivedCalls()).Count().IsEqualTo(1)
            .Because("how the scan unwinds does not matter here, only that it spends no request on the way out");
    }

    [Test]
    public async Task ScanAsync_WhenAFlakySourceRecoversEveryTime_AnnouncesTheRetryOnlyOnce()
    {
        var logger = new CapturingLogger<IntegrationScannerService>();
        var scanner = _registrations.CreateScanner(logger);
        var attempts = 0;
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++attempts % 2 == 1
                ? throw new TransientHttpRequestException("bad gateway")
                : Task.FromResult<VersionEnrichment?>(new VersionEnrichment(ScanSourceType.Changelog, "notes")));

        var result = await scanner.ScanAsync(ThreeVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
        await Assert.That(logger.Warnings.Count(w => w.Contains("retrying once"))).IsEqualTo(1)
            .Because("a source that fails then recovers is never parked, so the message could repeat for every version");
    }

    [Test]
    public async Task ScanAsync_JudgesTheRetryHintAgainstTheInjectedClock()
    {
        var now = new DateTimeOffset(2026, 08, 26, 12, 00, 00, TimeSpan.Zero);
        var clock = new FakeTimeProvider(now);
        var scanner = _registrations.CreateScanner(timeProvider: clock);

        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("rate-limited", retryAfter: now.AddMinutes(30)));
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "1.3.0 notes"));

        var result = await scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        await Assert.That(result.Versions.Single(v => v.VersionString == "1.3.0").Enrichments).IsEmpty()
            .Because("the enricher sets the hint from a TimeProvider, so the check that reads it must use the same one");
        _ = enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WhenTheRetryHintHasPassed_KeepsUsingTheSource()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException(
                "rate-limited", retryAfter: DateTimeOffset.UtcNow.AddSeconds(-5)));
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "1.3.0 notes"));

        var result = await _scanner.ScanAsync(TwoVersionScanWith(enricher), CancellationToken.None);

        var later = result.Versions.Single(v => v.VersionString == "1.3.0");
        await Assert.That(later.Enrichments.Count).IsEqualTo(1).Because("an elapsed hint means the same as no hint at all");
    }

    private ScanRequest ScanWith(IVersionEnricher enricher, params VersionInfo[] detectedVersions) =>
        IntegrationScannerServiceSetup.ScanWith(_registrations, enricher, detectedVersions);

    private ScanRequest TwoVersionScanWith(IVersionEnricher enricher) =>
        IntegrationScannerServiceSetup.TwoVersionScanWith(_registrations, enricher);

    private ScanRequest ThreeVersionScanWith(IVersionEnricher enricher) =>
        IntegrationScannerServiceSetup.ThreeVersionScanWith(_registrations, enricher);
}
