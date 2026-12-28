using NSubstitute;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.Orchestration.Tests.Scanning.ScanPipelineSetup;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// A scan end to end: its guards, the stages it reports, the request it builds, the pre-scan steps, and what it
/// hands the report writer.
/// </summary>
public sealed class ScanPipelineTests
{
    [Test]
    public async Task ExecuteScan_IntegrationNotFound_ReturnsEarly()
    {
        var store = new InMemoryScanStore { Target = null };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(Guid.NewGuid());

        await Assert.That(scanner.LastRequest).IsNull();
        await Assert.That(store.SourceStatesPersisted).IsFalse();
    }

    [Test]
    public async Task ExecuteScan_NoSources_ReturnsEarly()
    {
        var store = new InMemoryScanStore { Target = Target([]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(scanner.LastRequest).IsNull();
        await Assert.That(store.SourceStatesPersisted).IsFalse();
    }

    [Test]
    public async Task ExecuteScan_WithNewVersions_PersistsTransitionsAndInvokesReportWriter()
    {
        var source = Source();
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"), Delta("3.0.0"));
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(2, 0, 0, 0));

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Count).IsEqualTo(2);
        await Assert.That(store.Transitions.Count).IsEqualTo(2);
        await Assert.That(reportWriter.CallCount).IsEqualTo(1);
        await Assert.That(store.SourceStatesPersisted).IsTrue();
        await Assert.That(source.FailureCount).IsEqualTo(0);
        await Assert.That(source.LastScanError).IsEmpty();
        await Assert.That(source.LastScannedAt).IsNotNull();
    }

    /// <summary>New versions go in <see cref="ReportWriteContext.VersionDeltas"/>, so none is seen again.</summary>
    [Test]
    public async Task ExecuteScan_WithNewVersions_PassesNoRecordedDeltas()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, FakeIntegrationScanner.Returning(Delta("2.0.0")), reportWriter)
            .ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext!.RecordedDeltas).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_WithNewVersions_HandsTheWriterTheSources()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, FakeIntegrationScanner.Returning(Delta("2.0.0")), reportWriter)
            .ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext!.Sources.Select(s => s.Url))
            .IsEquivalentTo(store.Target.Sources.Select(s => s.Url));
    }

    [Test]
    public async Task ExecuteScan_WithNoNewVersions_HandsTheWriterTheSources()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, FakeIntegrationScanner.Returning(), reportWriter)
            .ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext!.Sources.Select(s => s.Url))
            .IsEquivalentTo(store.Target.Sources.Select(s => s.Url));
    }

    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task ExecuteScan_OnlineOrNot_TellsTheWriter(bool online, bool findsNewVersion)
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var reportWriter = new RecordingReportWriter();
        var scanner = findsNewVersion ? FakeIntegrationScanner.Returning(Delta("2.0.0")) : FakeIntegrationScanner.Returning();

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id, checkAdvisories: online);

        await Assert.That(reportWriter.LastContext!.CheckAdvisories).IsEqualTo(online);
    }

    [Test]
    public async Task ExecuteScan_WithNewVersions_ReportsEachStageWithItsCounts()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"), Delta("3.0.0"));
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(1, 0, 0, 0));
        var reporter = Substitute.For<IScanProgressReporter>();

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id, reporter);

        var id = store.Target.Id;
        await reporter.Received(1).ReportStartedAsync(id, "PaymentApi", Arg.Any<CancellationToken>());
        await reporter.Received(1).ReportScanningAsync(id, 1, Arg.Any<CancellationToken>());
        await reporter.Received(1).ReportVersionsFoundAsync(id, 2, Arg.Any<CancellationToken>());
        await reporter.Received(1).ReportCompletedAsync(id, 2, 1, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanParkedASource_ReportsItForTheSummary()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var parked = new ParkedSource(ScanSourceType.GitHubReleases, EnrichmentEnding.RateLimited, 2);
        var scanner = Substitute.For<IIntegrationScanner>();
        scanner.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(ScanResult.Empty with { Parked = [parked] });
        var reporter = Substitute.For<IScanProgressReporter>();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id, reporter);

        await reporter.Received(1).ReportParkedAsync(
            store.Target.Id,
            Arg.Is<IReadOnlyList<ParkedSource>>(p => p.Single() == parked),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_VersionsWithoutNotes_ReportsTheirCountPerReason()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = FakeIntegrationScanner.Returning(
            Delta("2.0.0") with { NoNotesReason = "no source configured" },
            Delta("3.0.0") with { NoNotesReason = "no source configured" },
            Delta("4.0.0"));
        var reporter = Substitute.For<IScanProgressReporter>();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id, reporter);

        await reporter.Received(1).ReportVersionsWithoutNotesAsync(
            store.Target.Id,
            Arg.Is<IReadOnlyDictionary<string, int>>(counts => counts.Count == 1 && counts["no source configured"] == 2),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_WithNoNewVersions_MarksSuccessAndWritesWithoutTransitions()
    {
        var source = Source();
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.CallCount).IsEqualTo(1);
        await Assert.That(reportWriter.LastContext!.HasTransitions).IsFalse();
        await Assert.That(store.Transitions.Count).IsEqualTo(0);
        await Assert.That(store.SourceStatesPersisted).IsTrue();
        await Assert.That(source.FailureCount).IsEqualTo(0);
        await Assert.That(source.LastScanError).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_VersionsKnownButTransitionsAlreadyExist_WritesWithoutTransitions()
    {
        var latestKnownVersionId = Guid.NewGuid();
        var toId = Guid.NewGuid();
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        store.Versions.Add(new IntegrationVersion(latestKnownVersionId, "1.0.0", DateTime.UtcNow, string.Empty, null));
        store.Versions.Add(new IntegrationVersion(toId, "2.0.0", DateTime.UtcNow, string.Empty, null));
        store.Transitions.Add(new VersionTransition
        {
            Id = Guid.NewGuid(),
            FromVersionId = latestKnownVersionId,
            ToVersionId = toId,
        });
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(0, 0, 0, notChecked: 1));

        var result = await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.CallCount).IsEqualTo(1)
            .Because("nothing is new, but the writer still runs, so a new advisory on the current version surfaces");
        await Assert.That(reportWriter.LastContext!.VersionDeltas).IsEmpty();
        await Assert.That(reportWriter.LastContext.VersionToTransitionId).IsEmpty()
            .Because("a writer handed the existing transition would treat this as a scan with deltas");
        await Assert.That(reportWriter.LastContext.LatestKnownVersion).IsEqualTo("1.0.0");
        await Assert.That(result.NotChecked).IsEqualTo(1);
    }

    [Test]
    public async Task ExecuteScan_VersionsKnownButTransitionsAlreadyExist_PassesTheVersionsItSawAgain()
    {
        var store = new InMemoryScanStore { Target = Target([Source()], latestKnownVersion: "1.0.0") };
        var known = new IntegrationVersion(Guid.NewGuid(), "2.0.0", DateTime.UtcNow, string.Empty, null);
        store.Versions.Add(known);
        store.Transitions.Add(new VersionTransition
        {
            Id = Guid.NewGuid(),
            FromVersionId = store.LatestKnownVersionId,
            ToVersionId = known.Id,
        });
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, FakeIntegrationScanner.Returning(Delta("2.0.0")), reportWriter)
            .ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext!.RecordedDeltas.Select(d => d.VersionString)).IsEquivalentTo(["2.0.0"]);
    }

    [Test]
    public async Task ExecuteScan_KnownVersionBesideANewOne_MapsTheKnownOneToItsStoredTransition()
    {
        var store = new InMemoryScanStore { Target = Target([Source()], latestKnownVersion: "0.9.0") };
        var known = new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow, string.Empty, null);
        store.Versions.Add(known);
        var storedTransitionId = Guid.NewGuid();
        store.Transitions.Add(new VersionTransition
        {
            Id = storedTransitionId,
            FromVersionId = store.LatestKnownVersionId,
            ToVersionId = known.Id,
        });
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, FakeIntegrationScanner.Returning(Delta("1.0.0"), Delta("2.0.0")), reportWriter)
            .ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext!.VersionToTransitionId["1.0.0"]).IsEqualTo(storedTransitionId);
    }

    [Test]
    public async Task ExecuteScan_PreScanStepRewritesUrl_PersistsNewUrlAndScansIt()
    {
        var source = Source(type: ScanSourceType.OpenApiSpec, url: "https://api.example.com");
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();
        var probeStep = new RecordingPreScanStep(target =>
        {
            foreach (var s in target.Sources)
                s.Url = "https://api.example.com/openapi.json";
        });

        await CreatePipeline(store, scanner, preScanSteps: [probeStep]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(probeStep.Invoked).IsTrue();
        await Assert.That(store.RewrittenSourceUrls[source.Id]).IsEqualTo("https://api.example.com/openapi.json");
        await Assert.That(scanner.LastRequest!.Sources[0].Url).IsEqualTo("https://api.example.com/openapi.json");
    }

    [Test]
    public async Task ExecuteScan_PreScanStepAddsASource_PersistsAndScansIt()
    {
        var source = Source(type: ScanSourceType.OpenApiSpec, url: "https://api.example.com/v1/openapi.json");
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();
        var added = Source(type: ScanSourceType.OpenApiSpec, url: "https://api.example.com/v2/openapi.json");
        var probeStep = new RecordingPreScanStep(target => target.Sources.Add(added));

        await CreatePipeline(store, scanner, preScanSteps: [probeStep]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.AddedSources).IsEquivalentTo([added]);
        await Assert.That(store.RewrittenSourceUrls).IsEmpty();
        await Assert.That(scanner.LastRequest!.Sources.Select(s => s.Url))
            .Contains("https://api.example.com/v2/openapi.json");
    }

    [Test]
    public async Task ExecuteScan_PreScanStepLeavesUrlUnchanged_DoesNotPersistUrl()
    {
        var target = Target([Source()]);
        var store = SubstituteStore(target);
        var probeStep = new RecordingPreScanStep();

        await CreatePipeline(store, FakeIntegrationScanner.Returning(), preScanSteps: [probeStep])
            .ExecuteScanAsync(target.Id);

        await Assert.That(probeStep.Invoked).IsTrue();
        await store.DidNotReceiveWithAnyArgs().PersistProbedSourcesAsync(default!, default!, default);
    }

    [Test]
    public async Task ExecuteScan_ClaimsNotesStoredWithinTheLastWeek()
    {
        var target = Target([Source()]);
        var store = SubstituteStore(target);

        await CreatePipeline(store, FakeIntegrationScanner.Returning()).ExecuteScanAsync(target.Id);

        var weekAgo = DateTime.UtcNow.AddDays(-7);
        await store.Received(1).ClaimVersionsAwaitingNotesAsync(
            target.Id,
            Arg.Is<DateTime>(since => Math.Abs((since - weekAgo).TotalMinutes) < 1),
            Arg.Any<EnrichmentKind>(),
            Arg.Any<bool>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ExecuteScan_PassesWhetherTheTargetTracksPrereleases_ToTheClaimAndTheScan(bool tracksPrerelease)
    {
        var target = Target([Source()]) with { TracksPrerelease = tracksPrerelease };
        var store = SubstituteStore(target);
        var scanner = FakeIntegrationScanner.Returning();

        await CreatePipeline(store, scanner).ExecuteScanAsync(target.Id);

        await store.Received(1).ClaimVersionsAwaitingNotesAsync(
            target.Id, Arg.Any<DateTime>(), Arg.Any<EnrichmentKind>(), tracksPrerelease, Arg.Any<int>(),
            Arg.Any<CancellationToken>());
        await Assert.That(scanner.Calls.Single().TracksPrerelease).IsEqualTo(tracksPrerelease);
    }

    /// <summary>A store that holds no versions, for a test that checks the calls a scan makes.</summary>
    private static IScanStore SubstituteStore(ScanTarget target)
    {
        var store = Substitute.For<IScanStore>();
        store.LoadScanTargetAsync(target.Id, Arg.Any<CancellationToken>()).Returns(target);
        store.ClaimVersionsAwaitingNotesAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(new Dictionary<string, NotesAwaitingRetry>());
        store.GetVersionStringsAsync(default, default).ReturnsForAnyArgs(Array.Empty<string>());
        return store;
    }

    [Test]
    public async Task ExecuteScan_BuildsScanRequestFromTarget()
    {
        var source = Source(type: ScanSourceType.OpenApiSpec, url: "https://api.payment.com/openapi.json");
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        var request = scanner.LastRequest;
        await Assert.That(request).IsNotNull();
        await Assert.That(request!.IntegrationId).IsEqualTo(store.Target.Id);
        await Assert.That(request.IntegrationName).IsEqualTo("PaymentApi");
        await Assert.That(request.Ecosystem).IsEqualTo("rest-api");
        await Assert.That(request.AfterVersion).IsEqualTo("1.0.0");
        await Assert.That(request.Sources.Count).IsEqualTo(1);
        await Assert.That(request.Sources[0].Type.Word).IsEqualTo("openapi-spec");
        await Assert.That(request.Sources[0].Ecosystem).IsEqualTo("rest-api")
            .Because("detectors are chosen by ecosystem, which may differ from the source type");
        await Assert.That(request.Sources[0].Url).IsEqualTo("https://api.payment.com/openapi.json");
        await Assert.That(request.IncludePrerelease).IsTrue()
            .Because("the pipeline asks for every version, and dropping prereleases is left to whoever reads the results");
    }

    [Test]
    public async Task ExecuteScan_PassesLatestKnownVersionAndDeltasToReportWriter()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var deltas = new[] { Delta("2.0.0") };
        var scanner = FakeIntegrationScanner.Returning(deltas);
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(1, 0, 0, 0));

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext).IsNotNull();
        await Assert.That(reportWriter.LastContext!.LatestKnownVersion).IsEqualTo("1.0.0");
        await Assert.That(reportWriter.LastContext.VersionDeltas.Count).IsEqualTo(1);
        await Assert.That(reportWriter.LastContext.IntegrationId).IsEqualTo(store.Target.Id);
    }

    [Test]
    public async Task ExecuteScan_NullLatestKnownVersion_PassesEmptyStringToReportContext()
    {
        var store = new InMemoryScanStore { Target = Target([Source()], latestKnownVersion: null) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        var reportWriter = new RecordingReportWriter(new ReportWriteResult(1, 0, 0, 0));

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target.Id);

        await Assert.That(reportWriter.LastContext).IsNotNull();
        await Assert.That(reportWriter.LastContext!.LatestKnownVersion).IsEqualTo(string.Empty)
            .Because("an empty floor makes the writer report the version as not checked, rather than ask OSV about a version that does not exist and call it clean");
    }

    [Test]
    public async Task ExecuteScan_WithInMemoryStoreNoReportWriterNoSteps_RunsWithoutDatabase()
    {
        var store = new InMemoryScanStore { Target = Target([Source(type: ScanSourceType.Npm)]) };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Count).IsEqualTo(1);
        await Assert.That(store.Transitions.Count).IsEqualTo(1);
        await Assert.That(store.SourceStatesPersisted).IsTrue();
    }

    [Test]
    public async Task ExecuteScan_HandsEachSourceItsStoredVersionRange()
    {
        var source = new ScanSourceState
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.GitHubReleases,
            Ecosystem = string.Empty,
            Url = "https://github.com/grpc/grpc-dotnet",
            FirstVersion = "2.47.0-pre1",
            EndVersion = "3.0.0",
        };
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(scanner.LastRequest!.Sources.Single().FirstVersion).IsEqualTo("2.47.0-pre1");
        await Assert.That(scanner.LastRequest!.Sources.Single().EndVersion).IsEqualTo("3.0.0");
    }

    [Test]
    public async Task ExecuteScan_HandsEachSourceItsStoredDetectorState()
    {
        var source = Source();
        source.DetectorState = "stored";
        var store = new InMemoryScanStore { Target = Target([source]) };
        var scanner = FakeIntegrationScanner.Returning();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(scanner.LastRequest!.Sources.Single().DetectorState).IsEqualTo("stored");
    }
}
