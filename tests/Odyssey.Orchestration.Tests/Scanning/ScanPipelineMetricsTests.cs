using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>The counters and the histogram a scan records, on success, on failure and on a lost write race.</summary>
public sealed class ScanPipelineMetricsTests
{
    private static ScanSourceState Source() =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.Npm,
            Ecosystem = "npm",
            Url = "https://registry.npmjs.org",
        };

    private static ScanTarget Target() =>
        new(Guid.NewGuid(), "lodash", "npm", "lodash", "1.0.0", [Source()]);

    private static IntegrationVersion Stored(string version, string metadata) =>
        new(Guid.CreateVersion7(), version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), string.Empty, metadata);

    private static VersionInfo Candidate(string version, string metadata) =>
        new(version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), metadata);

    private static VersionDelta Delta(string version) =>
        new(version, DateTime.UtcNow, [], null);

    [Test]
    public async Task ExecuteScan_CountsTheScanAsActiveUntilItEnds()
    {
        var store = new InMemoryScanStore { Target = Target() };
        using var active = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.ActiveScans);

        await ScanPipelineBuilder.BuildPipeline(store).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(active.Select(m => m.Value)).IsEquivalentTo([1, -1]);
    }

    [Test]
    public async Task ExecuteScan_RecordsHowLongTheScanTook()
    {
        var store = new InMemoryScanStore { Target = Target() };
        using var duration = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.ScanDuration);

        await ScanPipelineBuilder.BuildPipeline(store).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(duration.Single().Value).IsGreaterThanOrEqualTo(0d);
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanCompletes_CountsASuccess()
    {
        var store = new InMemoryScanStore { Target = Target() };
        using var completed = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.CompletedScans);

        await ScanPipelineBuilder.BuildPipeline(store).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(completed.Select(m => m.Tag("result"))).IsEquivalentTo(["success"]);
    }

    [Test]
    public async Task ExecuteScan_WhenTheStoreReportsAConflict_CountsAConflict()
    {
        var store = new ConflictingScanStore { Target = Target() };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        using var completed = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.CompletedScans);

        await Assert.That(async () =>
                await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id))
            .Throws<ScanStorageConflictException>();

        await Assert.That(completed.Select(m => m.Tag("result"))).IsEquivalentTo(["conflict"]);
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanFails_CountsAFailure()
    {
        var store = new InMemoryScanStore { Target = Target() };
        var scanner = FakeIntegrationScanner.Throwing(new InvalidOperationException("the detector broke"));
        using var completed = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.CompletedScans);

        await Assert.That(async () =>
                await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id))
            .Throws<InvalidOperationException>();

        await Assert.That(completed.Select(m => m.Tag("result"))).IsEquivalentTo(["failure"]);
    }

    [Test]
    public async Task ExecuteScan_CountsTheReportsWritten()
    {
        var store = new InMemoryScanStore { Target = Target() };
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(2, 0, 0, 0));
        using var generated = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.ReportsGenerated);

        await ScanPipelineBuilder.BuildPipeline(store, FakeIntegrationScanner.Returning(Delta("2.0.0")), reportWriter)
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(generated.Select(m => m.Value)).IsEquivalentTo([2L]);
    }

    [Test]
    public async Task ExecuteScan_WhenNoReportIsWritten_RecordsNoReportCount()
    {
        var store = new InMemoryScanStore { Target = Target() };
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(0, 0, 0, 0));
        using var generated = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.ReportsGenerated);

        await ScanPipelineBuilder.BuildPipeline(store, reportWriter: reportWriter).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(generated).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanDidNotEnumerate_CountsTheStandingDiffAsSkipped()
    {
        var store = new InMemoryScanStore { Target = Target() };
        using var skipped = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.StandingDiffsSkipped);

        await ScanPipelineBuilder.BuildPipeline(store).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(skipped.Select(m => m.JoinTags("ecosystem"))).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task ExecuteScan_RestatementCandidates_AreCountedByResult()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        store.Versions.Add(Stored("1.1.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner().WithRestatementCandidates(
            Candidate("1.0.0", """{"npm":{"isDeprecated":true}}"""),
            Candidate("1.1.0", """{"npm":{"isDeprecated":false}}"""),
            Candidate("0.9.0", """{"npm":{"isDeprecated":false}}"""));
        using var restated = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.VersionsRestated);

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var byResult = restated.GroupBy(m => m.Tag("result")).ToDictionary(g => g.Key, g => g.Sum(m => m.Value));
        await Assert.That(byResult["changed"]).IsEqualTo(1);
        await Assert.That(byResult["unchanged"]).IsEqualTo(1);
        await Assert.That(byResult["dropped"]).IsEqualTo(1);
    }
}
