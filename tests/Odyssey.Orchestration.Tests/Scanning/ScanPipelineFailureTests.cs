using NSubstitute;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.Orchestration.Tests.Scanning.ScanPipelineSetup;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>A scan that fails, is cancelled or loses a write race: what it reports, and what it saves.</summary>
public sealed class ScanPipelineFailureTests
{
    [Test]
    public async Task ExecuteScan_WhenTheScanFailsBeforeDetection_ChargesNoScannedSource()
    {
        var healthy = Source(failureCount: 2);
        var brokenCredential = Source(credentialError: "Failed to decrypt auth token");
        var store = new InMemoryScanStore { Target = Target([healthy, brokenCredential]) };
        var scanner = FakeIntegrationScanner.Throwing(new InvalidOperationException("Scan error"));

        await Assert.That(async () => await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id))
            .ThrowsExactly<InvalidOperationException>();

        await Assert.That(healthy.FailureCount).IsEqualTo(2)
            .Because("a scanner fault is not any one source's doing");
        await Assert.That(brokenCredential.FailureCount).IsEqualTo(1)
            .Because("the broken credential was charged before the scan");
        await Assert.That(brokenCredential.LastScanError).IsEqualTo("Failed to decrypt auth token");
        await Assert.That(store.SourceStatesPersisted).IsTrue();
    }

    [Test]
    public async Task ExecuteScan_CancelledToken_PropagatesCancellation()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await CreatePipeline(store, scanner)
                .ExecuteScanAsync(store.Target.Id, cancellationToken: cts.Token))
            .ThrowsExactly<OperationCanceledException>();
    }

    /// <summary>
    /// A scan its caller cancelled is not a failure; the caller knows why it cancelled and says so.
    /// Otherwise a scan cut off by a deadline would report failing twice.
    /// </summary>
    [Test]
    public async Task ExecuteScan_CallerCancelsMidScan_ReportsNoFailureButKeepsSourceState()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var reporter = Substitute.For<IScanProgressReporter>();
        using var cts = new CancellationTokenSource();
        var cancellingStep = new RecordingPreScanStep(_ =>
        {
            cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
        });

        await Assert.That(async () => await CreatePipeline(store, FakeIntegrationScanner.Returning(), preScanSteps: [cancellingStep])
                .ExecuteScanAsync(store.Target.Id, reporter, cancellationToken: cts.Token))
            .ThrowsExactly<OperationCanceledException>();

        await reporter.DidNotReceive().ReportFailedAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await Assert.That(store.SourceStatesPersisted).IsTrue();
    }

    /// <summary>An HTTP client's own timeout is a cancellation nobody asked for, so it is still a failure.</summary>
    [Test]
    public async Task ExecuteScan_CancellationTheCallerDidNotAskFor_IsReportedFailed()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var reporter = Substitute.For<IScanProgressReporter>();
        var timingOutStep = new RecordingPreScanStep(_ =>
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));

        await Assert.That(async () => await CreatePipeline(store, FakeIntegrationScanner.Returning(), preScanSteps: [timingOutStep])
                .ExecuteScanAsync(store.Target.Id, reporter))
            .ThrowsExactly<TaskCanceledException>();

        await reporter.Received(1).ReportFailedAsync(
            store.Target.Id, Arg.Is<string>(e => e.Contains("HttpClient.Timeout")), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_WhenTheStoreReportsAConflict_LeavesSourceHealthUntouched()
    {
        var source = Source(failureCount: 4);
        var store = new ConflictingScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"))
            .WithDetectorFailure(source.Id, new HttpRequestException("Connection refused"));
        var reporter = Substitute.For<IScanProgressReporter>();

        await Assert.That(async () =>
                await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target!.Id, reporter))
            .Throws<ScanStorageConflictException>();

        await Assert.That(source.Status).IsEqualTo(ScanSourceStatus.Unreachable)
            .Because("charged in memory but never written: the save lost the race, and replaying it would lose again");
        await Assert.That(store.SourceStatesPersisted).IsFalse()
            .Because("overlapping scans of one entry are routine and the loser fails, so charging its sources would in time mark healthy ones unreachable");
        await reporter.Received(1).ReportFailedAsync(store.Target!.Id, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_WhenTheVersionsFailToPersist_KeepsTheStoredDetectorState()
    {
        var source = Source();
        source.DetectorState = "stored";
        var store = new ConflictingScanStore(new InvalidOperationException("boom")) { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0")).WithDetectorState(source.Id, "seen");

        await Assert.That(async () => await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target!.Id))
            .Throws<InvalidOperationException>();

        await Assert.That(store.SourceStatesPersisted).IsTrue();
        await Assert.That(source.DetectorState).IsEqualTo("stored")
            .Because("saving the new state without its version would skip that version on every later scan");
    }

    [Test]
    public async Task ExecuteScan_WhenTheStoreFailsAfterDetection_ChargesSourcesOnlyWithWhatTheirDetectorsReported()
    {
        var answering = Source(failureCount: 3);
        var failing = Source();
        var store = new ConflictingScanStore(new InvalidOperationException("boom"))
        {
            Target = Target([answering, failing]),
        };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"))
            .WithDetectorFailure(failing.Id, new HttpRequestException("Connection refused"));

        await Assert.That(async () =>
                await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target!.Id))
            .Throws<InvalidOperationException>();

        await Assert.That(answering.FailureCount).IsEqualTo(0)
            .Because("the storage fault still fails the scan, but the sources answered before it happened");
        await Assert.That(failing.FailureCount).IsEqualTo(1);
        await Assert.That(store.SourceStatesPersisted).IsTrue();
    }
}
