using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Orchestration.Scanning.Tests;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.Orchestration.Tests.Scanning.ScanPipelineSetup;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// Each source is charged with what its own detector or enricher reported, and keeps the state its detector returned.
/// </summary>
public sealed class ScanPipelineSourceHealthTests
{
    [Test]
    public async Task ExecuteScan_AllSourcesFailCredential_DoesNotScan()
    {
        var source = Source(credentialError: "Failed to decrypt auth token");
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        var reporter = Substitute.For<IScanProgressReporter>();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id, reporter);

        await Assert.That(scanner.LastRequest).IsNull();
        await reporter.Received(1).ReportFailedAsync(store.Target.Id, "No usable sources", Arg.Any<CancellationToken>());
        await Assert.That(store.SourceStatesPersisted).IsTrue();
        await Assert.That(source.FailureCount).IsEqualTo(1);
        await Assert.That(source.LastScanError).IsEqualTo("Failed to decrypt auth token");
    }

    [Test]
    public async Task ExecuteScan_WhenOneDetectorFails_ChargesOnlyThatSource()
    {
        var failing = Source(failureCount: 2);
        var answering = Source(failureCount: 3);
        var store = new InMemoryScanStore { Target = Target([failing, answering]) };
        var scanner = FakeIntegrationScanner.Returning()
            .WithDetectorFailure(failing.Id, new HttpRequestException("Connection refused"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(failing.FailureCount).IsEqualTo(3);
        await Assert.That(failing.LastScanError).IsEqualTo("Scan failed: Connection refused");
        await Assert.That(answering.FailureCount).IsEqualTo(0);
        await Assert.That(answering.LastScanError).IsEmpty();
        await Assert.That(store.SourceStatesPersisted).IsTrue();
    }

    [Test]
    public async Task ExecuteScan_ARegistrySourceNoDetectorRanOn_IsLeftUntouched()
    {
        var unpolled = Source(failureCount: 2);
        var store = new InMemoryScanStore { Target = Target([unpolled]) };

        await CreatePipeline(store, new NoOutcomeScanner()).ExecuteScanAsync(store.Target.Id);

        await Assert.That(unpolled.FailureCount).IsEqualTo(2)
            .Because("a source never polled has neither succeeded nor failed");
        await Assert.That(unpolled.LastScannedAt).IsNull();
    }

    [Test]
    public async Task ExecuteScan_AnEnrichmentSourceNoEnricherAsked_IsLeftUntouched()
    {
        var enrichment = Source(type: ScanSourceType.GitHubReleases, ecosystem: "", failureCount: 2);
        var store = new InMemoryScanStore { Target = Target([enrichment]) };

        await CreatePipeline(store, FakeIntegrationScanner.Returning()).ExecuteScanAsync(store.Target.Id);

        await Assert.That(enrichment.FailureCount).IsEqualTo(2)
            .Because("the usual scan finds no new version, so no enricher runs and nothing is true of the source");
        await Assert.That(enrichment.LastScannedAt).IsNull();
    }

    [Test]
    public async Task ExecuteScan_ConsecutiveCredentialFailures_MarksSourceUnreachable()
    {
        var source = Source(credentialError: "Failed to decrypt auth token", failureCount: 4);
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.FailureCount).IsEqualTo(5);
        await Assert.That(source.Status).IsEqualTo(ScanSourceStatus.Unreachable);
    }

    [Test]
    public async Task ExecuteScan_ASourceThatFailsFewerThanFiveScansInARow_StaysActive()
    {
        var source = Source(failureCount: 3);
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning()
            .WithDetectorFailure(source.Id, new HttpRequestException("Connection refused"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.FailureCount).IsEqualTo(4);
        await Assert.That(source.Status).IsEqualTo(ScanSourceStatus.Active);
    }

    [Test]
    public async Task ExecuteScan_AnUnreachableSourceThatAnswersAgain_IsActive()
    {
        var source = Source(failureCount: 5, status: ScanSourceStatus.Unreachable);
        var store = new InMemoryScanStore { Target = Target([source]) };

        await CreatePipeline(store, FakeIntegrationScanner.Returning()).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.Status).IsEqualTo(ScanSourceStatus.Active);
    }

    [Test]
    public async Task ExecuteScan_WhenADetectorFailsInternally_SummarisesTheSourceError()
    {
        var source = Source();
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning()
            .WithDetectorFailure(source.Id, new InvalidOperationException("Scan error"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.SourceStatesPersisted).IsTrue();
        await Assert.That(source.FailureCount).IsEqualTo(1);

        await Assert.That(source.LastScanError)
            .IsEqualTo("Scan failed with an internal error. See the scan logs for details.")
            .Because("users see LastScanError, and an internal failure's message is no use to them; the logs get it all");
        await Assert.That(source.LastScanError).DoesNotContain("Scan error");
    }

    [Test]
    public async Task ExecuteScan_WhenASourceCannotBeReached_KeepsTheReasonInTheSourceError()
    {
        var source = Source();
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning().WithDetectorFailure(
            source.Id, new HttpRequestException("The remote returned 503 (Service Unavailable)."));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.LastScanError)
            .IsEqualTo("Scan failed: The remote returned 503 (Service Unavailable).")
            .Because("a failure that describes how the source behaved is something its owner can act on");
    }

    [Test]
    public async Task ExecuteScan_WhenASourceServesInvalidData_KeepsTheReasonInTheSourceError()
    {
        var source = Source();
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning().WithDetectorFailure(
            source.Id, new InvalidDataException("Spec is not a valid OpenAPI document."));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.LastScanError).IsEqualTo("Scan failed: Spec is not a valid OpenAPI document.")
            .Because("a spec that will not parse is the source's content, and its owner can fix it");
    }

    [Test]
    public async Task ExecuteScan_ADetectorThatFailsEveryScan_MarksItsSourceUnreachable()
    {
        var registrations = new FakeScannerRegistrations();
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SourceDescriptor>().Url == DeadFeedUrl
                ? Task.FromException<VersionDetection>(new HttpRequestException("Connection refused"))
                : Task.FromResult(new VersionDetection([], Enumerated: false)));
        registrations.AddDetector("rest-api", detector);
        var dead = Source(url: DeadFeedUrl);
        var healthy = Source();
        var store = new InMemoryScanStore { Target = Target([dead, healthy]) };
        var pipeline = CreatePipeline(store, registrations.CreateScanner());

        for (var scan = 0; scan < 5; scan++)
            await pipeline.ExecuteScanAsync(store.Target.Id);

        await Assert.That(dead.FailureCount).IsEqualTo(5)
            .Because("the real scanner never throws for a failed source, so the count comes from its result");
        await Assert.That(dead.Status).IsEqualTo(ScanSourceStatus.Unreachable);
        await Assert.That(dead.LastScanError).IsEqualTo("Scan failed: Connection refused");
        await Assert.That(healthy.FailureCount).IsEqualTo(0);
        await Assert.That(healthy.Status).IsEqualTo(ScanSourceStatus.Active);
    }

    /// <summary>Every scan finds 2.0.0 new, so the enricher is asked each time and never answers.</summary>
    [Test]
    public async Task ExecuteScan_AnEnricherThatFailsEveryScan_MarksItsSourceUnreachable()
    {
        var registrations = new FakeScannerRegistrations();
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection([new VersionInfo("2.0.0", DateTime.UtcNow)], Enumerated: false));
        registrations.AddDetector("rest-api", detector);
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<VersionEnrichment?>(new HttpRequestException("Bad credentials")));
        registrations.AddEnricher(ScanSourceType.GitHubReleases, enricher);
        var enrichment = Source(url: "https://github.com/owner/repo", type: ScanSourceType.GitHubReleases, ecosystem: "");
        var store = new InMemoryScanStore { Target = Target([Source(), enrichment]) };
        var pipeline = CreatePipeline(store, registrations.CreateScanner());

        for (var scan = 0; scan < 5; scan++)
            await pipeline.ExecuteScanAsync(store.Target.Id);

        await Assert.That(enrichment.FailureCount).IsEqualTo(5);
        await Assert.That(enrichment.Status).IsEqualTo(ScanSourceStatus.Unreachable);
        await Assert.That(enrichment.LastScanError).IsEqualTo("Scan failed: Bad credentials");
    }

    private const string DeadFeedUrl = "https://dead.example.com/v3/index.json";

    /// <summary>A scanner whose detectors ran on no source, as when none is registered for the ecosystem.</summary>
    private sealed class NoOutcomeScanner : IIntegrationScanner
    {
        public Task<ScanResult> ScanAsync(ScanRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ScanResult.Empty);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ExecuteScan_WhenTheScanCommits_SavesTheReturnedDetectorState(bool findsVersions)
    {
        var source = Source();
        source.DetectorState = "stored";
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = (findsVersions ? FakeIntegrationScanner.Returning(Delta("2.0.0")) : FakeIntegrationScanner.Returning())
            .WithDetectorState(source.Id, "seen");

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.DetectorState).IsEqualTo("seen");
        await Assert.That(store.SourceStatesPersisted).IsTrue();
    }

    [Test]
    public async Task ExecuteScan_WhenTheDetectorReturnsNoState_KeepsTheStoredOne()
    {
        var source = Source();
        source.DetectorState = "stored";
        var store = new InMemoryScanStore { Target = Target([source]) };

        await CreatePipeline(store, FakeIntegrationScanner.Returning(Delta("2.0.0"))).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.DetectorState).IsEqualTo("stored");
    }

    [Test]
    public async Task ExecuteScan_WhenTheDetectorReturnsAnEmptyState_KeepsTheStoredOne()
    {
        var source = Source();
        source.DetectorState = "stored";
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0")).WithDetectorState(source.Id, string.Empty);

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(source.DetectorState).IsEqualTo("stored");
    }
}
