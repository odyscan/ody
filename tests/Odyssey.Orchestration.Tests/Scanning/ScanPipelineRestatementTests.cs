using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>A scan restates the versions it already holds, even when it finds nothing new.</summary>
public sealed class ScanPipelineRestatementTests
{
    private const string NuGetUrl = "https://api.nuget.org/v3/index.json";

    private static ScanSourceState Source() =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.NuGet,
            Ecosystem = "npm",
            Url = NuGetUrl,
            CredentialError = string.Empty,
            FailureCount = 0,
            Status = ScanSourceStatus.Active,
        };

    private static ScanTarget Target(IReadOnlyList<ScanSourceState> sources, string? latestKnownVersion = "1.0.0") =>
        new(Guid.NewGuid(), "lodash", "npm", "lodash", latestKnownVersion, [.. sources]);

    private static IntegrationVersion Stored(string version, string metadata) =>
        new(Guid.CreateVersion7(), version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            "the original notes", metadata);

    private static VersionInfo Candidate(string version, string metadata) =>
        new(version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), metadata);

    private static JsonObject Npm(IntegrationVersion version) =>
        JsonNode.Parse(version.Metadata!)!.AsObject()["npm"]!.AsObject();

    [Test]
    public async Task ExecuteScan_WithNoNewVersions_StillRestatesAVersionItHolds()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false,"license":"MIT"}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("1.0.0", """{"npm":{"isDeprecated":true}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var restated = store.Versions.Single(v => v.Version == "1.0.0");
        await Assert.That(Npm(restated)["isDeprecated"]!.GetValue<bool>()).IsTrue();

        await Assert.That(Npm(restated)["license"]!.GetValue<string>()).IsEqualTo("MIT")
            .Because("other writers share the bag, so a key the restatement lacks is left alone");
    }

    [Test]
    public async Task ExecuteScan_Restatement_LeavesReleaseNotesAndDateAlone()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("1.0.0", """{"npm":{"isDeprecated":true}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var restated = store.Versions.Single(v => v.Version == "1.0.0");
        await Assert.That(restated.ReleaseNotes).IsEqualTo("the original notes");
        await Assert.That(restated.ReleasedAt).IsEqualTo(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    [Test]
    public async Task ExecuteScan_Restatement_ProducesNoTransition()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var reportWriter = new RecordingReportWriter();
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("1.0.0", """{"npm":{"isDeprecated":true}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Transitions).IsEmpty();
        await Assert.That(reportWriter.LastContext!.HasTransitions).IsFalse();
    }

    [Test]
    public async Task ExecuteScan_CandidateWeDoNotHold_IsDropped()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("0.9.0", """{"npm":{"isDeprecated":true}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0"])
            .Because("a version below every version held is neither a delta, a restatement nor a backport");
    }

    [Test]
    public async Task ExecuteScan_CandidateWeDoNotHoldThatAProjectRuns_IsRecordedWithoutATransition()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) with { RunVersions = ["0.9.0"] } };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var reportWriter = new RecordingReportWriter();
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(
                Candidate("0.9.0", """{"npm":{"isDeprecated":true}}"""),
                Candidate("0.8.0", """{"npm":{"isDeprecated":false}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "0.9.0"])
            .Because("a project runs it, and a version with no row is never checked for advisories");
        var recorded = store.Versions.Single(v => v.Version == "0.9.0");
        await Assert.That(Npm(recorded)["isDeprecated"]!.GetValue<bool>()).IsTrue();
        await Assert.That(recorded.ReleasedAt).IsEqualTo(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await Assert.That(store.Transitions).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_FloorNotHeld_AwaitsItsMetadataAndRecordsItFromItsCandidate()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("1.0.0", """{"npm":{"hasTypes":true,"license":"MIT"}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new()
        {
            MetadataComparers = [new HasTypesComparer()],
        })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.Calls.Single().VersionsAwaitingMetadata).IsEquivalentTo(["1.0.0"])
            .Because("a local scan's floor is the version the workspace runs, so it is the baseline whose metadata every report compares");
        await Assert.That(Npm(store.Versions.Single(v => v.Version == "1.0.0"))["license"]!.GetValue<string>())
            .IsEqualTo("MIT");
    }

    [Test]
    public async Task ExecuteScan_RunVersionsHeld_AwaitOnlyTheOnesItsComparerCannotRead()
    {
        var store = new InMemoryScanStore
        {
            Target = Target([Source()]) with { RunVersions = ["0.9.0", "0.8.0", "0.7.0"] },
        };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"hasTypes":true}}"""));
        store.Versions.Add(Stored("0.9.0", """{"npm":{"hasTypes":true}}"""));
        store.Versions.Add(new IntegrationVersion(Guid.CreateVersion7(), "0.8.0", DateTime.UtcNow, string.Empty, null));
        store.Versions.Add(Stored("0.7.0", """{"npm":{"isDeprecated":false,"deprecationMessage":null}}"""));
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new()
        {
            MetadataComparers = [new HasTypesComparer()],
        })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.Calls.Single().VersionsAwaitingMetadata).IsEquivalentTo(["0.8.0", "0.7.0"])
            .Because("a thin bag is what a failed baseline fetch leaves behind, and it must not read as held for good");
    }

    [Test]
    public async Task ExecuteScan_FloorAProjectRunsInAnotherCase_AwaitsItInTheProjectsSpelling()
    {
        var store = new InMemoryScanStore
        {
            Target = Target([Source()], latestKnownVersion: "1.0.0-rc1") with { RunVersions = ["1.0.0-RC1"] },
        };
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new()
        {
            MetadataComparers = [new HasTypesComparer()],
        })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.Calls.Single().VersionsAwaitingMetadata).IsEquivalentTo(["1.0.0-RC1"])
            .Because("of two spellings of one version, the one a project runs wins, as in the catch-up");
    }

    [Test]
    public async Task ExecuteScan_EcosystemWithNoComparer_AwaitsNoMetadata()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.Calls.Single().VersionsAwaitingMetadata).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_NoFloor_AwaitsNoMetadataForIt()
    {
        var store = new InMemoryScanStore { Target = Target([Source()], latestKnownVersion: null) };
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new()
        {
            MetadataComparers = [new HasTypesComparer()],
        })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.Calls.Single().VersionsAwaitingMetadata).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_CandidateAProjectRunsInAnotherCase_IsRecordedInTheRegistrysSpelling()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) with { RunVersions = ["0.9.0-BETA"] } };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("0.9.0-beta", """{"npm":{"isDeprecated":false}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "0.9.0-beta"]);
    }

    [Test]
    public async Task ExecuteScan_CandidateAProjectRunsHeldInAnotherCase_IsNotRecordedAgain()
    {
        var store = new InMemoryScanStore
        {
            Target = Target([Source()]) with { Ecosystem = "nuget", RunVersions = ["0.9.0-beta"] },
        };
        store.Versions.Add(Stored("0.9.0-Beta", """{"nuget":{"isListed":true}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(
                Candidate("0.9.0-Beta", """{"nuget":{"isListed":true}}"""),
                Candidate("0.9.0-beta", """{"nuget":{"isListed":true}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["0.9.0-Beta"])
            .Because("the NuGet spelling already held answers for both");
    }

    [Test]
    public async Task ExecuteScan_TwoUnheldSpellingsOfAVersionAProjectRuns_RecordsOnlyTheSpellingItRuns()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) with { RunVersions = ["0.9.0-beta"] } };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(
                Candidate("0.9.0-Beta", """{"npm":{"isDeprecated":false}}"""),
                Candidate("0.9.0-beta", """{"npm":{"isDeprecated":false}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "0.9.0-beta"]);
    }

    [Test]
    public async Task ExecuteScan_CatchUpRecordsAVersion_TellsTheHooksOnceItsRowIsHeld()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) with { RunVersions = ["0.9.0"] } };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("0.9.0", """{"npm":{"isDeprecated":false}}"""));
        var hook = new RecordingRunVersionsHook(store);

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new() { RunVersionsRecordedHooks = [hook] })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(hook.Recorded).IsEquivalentTo([(store.Target.Id, "0.9.0")]);
        await Assert.That(hook.RowsHeldWhenTold).IsTrue()
            .Because("the version is recorded after the pre-scan advisory refresh ran, so a hook checks it before any report is graded");
    }

    [Test]
    public async Task ExecuteScan_WhenTheCatchUpLosesARace_TellsNoHook()
    {
        var store = new ConflictingPersistStore { Target = Target([Source()]) with { RunVersions = ["0.9.0"] } };
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("0.9.0", """{"npm":{"isDeprecated":false}}"""));
        var hook = new RecordingRunVersionsHook(store);

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new() { RunVersionsRecordedHooks = [hook] })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(hook.Recorded).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_WhenTheCatchUpLosesARace_TheScanStillSucceeds()
    {
        var store = new ConflictingPersistStore { Target = Target([Source()]) with { RunVersions = ["0.9.0"] } };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("0.9.0", """{"npm":{"isDeprecated":false}}"""));

        var result = await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(result).IsNotNull();
        await Assert.That(store.SourceStatesPersisted).IsTrue()
            .Because("the catch-up loses only to a concurrent scan recording the same row, whose row is as good");
    }

    [Test]
    public async Task ExecuteScan_WhenEveryCandidateMatchesTheStoredRow_WritesNothing()
    {
        var store = new RecordingScanStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false,"license":"MIT"}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("1.0.0", """{"npm":{"isDeprecated":false}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.RestatementsWritten).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_CandidateWeDoNotHoldThatNoProjectRuns_WritesNoVersion()
    {
        var store = new CallCountingStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("0.9.0", """{"npm":{"isDeprecated":false}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.PersistCalls).IsEqualTo(0);
    }

    [Test]
    public async Task ExecuteScan_WhenNothingIsRestated_WritesNoRestatement()
    {
        var store = new CallCountingStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));

        await ScanPipelineBuilder.BuildPipeline(store, new FakeIntegrationScanner()).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.RestateCalls).IsEqualTo(0);
    }

    [Test]
    public async Task ExecuteScan_WhenRestatingFails_TheScanStillSucceeds()
    {
        var store = new FailingRestatementStore { Target = Target([Source()]) };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("1.0.0", """{"npm":{"isDeprecated":true}}"""));

        var result = await ScanPipelineBuilder.BuildPipeline(store, scanner)
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.WasAsked).IsTrue();
        await Assert.That(result).IsNotNull();
        await Assert.That(store.SourceStatesPersisted).IsTrue()
            .Because("a metadata refresh no report depends on must not cost a scan its findings; the next scan restates again");
    }

    private sealed class FailingRestatementStore : InMemoryScanStore
    {
        public bool WasAsked { get; private set; }

        public override Task ApplyRestatementsAsync(
            Guid integrationId,
            IReadOnlyList<VersionRestatement> restatements,
            CancellationToken ct)
        {
            WasAsked = true;
            return Task.FromException(new InvalidOperationException("the metadata write timed out"));
        }
    }

    private sealed class CallCountingStore : InMemoryScanStore
    {
        public int PersistCalls { get; private set; }

        public int RestateCalls { get; private set; }

        public override Task PersistVersionsAndTransitionsAsync(
            Guid integrationId,
            IReadOnlyList<IntegrationVersion> versions,
            IReadOnlyList<VersionTransition> newTransitions,
            CancellationToken ct)
        {
            PersistCalls++;
            return base.PersistVersionsAndTransitionsAsync(integrationId, versions, newTransitions, ct);
        }

        public override Task ApplyRestatementsAsync(
            Guid integrationId, IReadOnlyList<VersionRestatement> restatements, CancellationToken ct)
        {
            RestateCalls++;
            return base.ApplyRestatementsAsync(integrationId, restatements, ct);
        }
    }

    private sealed class ConflictingPersistStore : InMemoryScanStore
    {
        public override Task PersistVersionsAndTransitionsAsync(
            Guid integrationId,
            IReadOnlyList<IntegrationVersion> versions,
            IReadOnlyList<VersionTransition> newTransitions,
            CancellationToken ct) =>
            Task.FromException(new ScanStorageConflictException("a concurrent scan recorded it first"));
    }

    private sealed class RecordingRunVersionsHook(InMemoryScanStore store) : IRunVersionsRecordedHook
    {
        public List<(Guid IntegrationId, string Version)> Recorded { get; } = [];

        public bool RowsHeldWhenTold { get; private set; }

        public Task OnRecordedAsync(Guid integrationId, IReadOnlyList<string> versions, CancellationToken ct)
        {
            Recorded.AddRange(versions.Select(v => (integrationId, v)));
            RowsHeldWhenTold = versions.All(v => store.Versions.Any(row => row.Version == v));
            return Task.CompletedTask;
        }
    }

    /// <summary>Reads a bag as the npm comparer does: only one holding the version's own document.</summary>
    private sealed class HasTypesComparer : IVersionMetadataComparer
    {
        public string Ecosystem => "npm";

        public bool CanCompare(JsonObject? bag) => bag?["npm"]?["hasTypes"] is not null;

        public VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target) =>
            VersionMetadataComparison.None;

        public string? DeprecationNote(VersionMetadata version) => null;
    }
}
