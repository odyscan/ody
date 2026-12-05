using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// A backport is recorded like a new version, but off the chain from the floor, and reaches the reports through
/// the stored span rather than as a scan delta.
/// </summary>
public sealed class ScanPipelineBackportTests
{
    private static ScanTarget Target() =>
        new(Guid.NewGuid(), "brace-expansion", "npm", "brace-expansion", "4.0.1",
        [
            new ScanSourceState
            {
                Id = Guid.NewGuid(),
                Type = ScanSourceType.Npm,
                Ecosystem = "npm",
                Url = "https://registry.npmjs.org",
                CredentialError = string.Empty,
                Status = ScanSourceStatus.Active,
            },
        ]);

    private static IntegrationVersion Stored(string version) =>
        new(Guid.CreateVersion7(), version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), string.Empty, null);

    private static VersionDelta Backport(string version, string from) =>
        new(version, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            [new VersionEnrichment(ScanSourceType.Changelog, $"notes for {version}")], null)
        {
            TransitionDirective = new TransitionDirective(ForceBreaking: false, TransitionMetadata: null) { FromVersion = from },
        };

    private static VersionInfo Candidate(string version) =>
        new(version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), RegistryStandingBag.Bag(RegistryStanding.Offered).ToJsonString());

    private static VersionDelta New(string version) =>
        new(version, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc), [], null);

    private static InMemoryScanStore StoreHolding(params string[] versions)
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.AddRange(versions.Select(Stored));
        store.LatestKnownVersionId = store.Versions.Single(v => v.Version == "4.0.1").Id;
        return store;
    }

    [Test]
    public async Task ExecuteScan_AsksTheScannerWithTheVersionsItHolds()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.LastRequest!.HeldVersions).IsEquivalentTo(["1.1.11", "4.0.1"]);
    }

    [Test]
    public async Task ExecuteScan_Backport_IsRecordedWithItsNotesAndATransitionFromItsPredecessor()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        var scanner = new FakeIntegrationScanner().WithBackports(Backport("1.1.12", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var backport = store.Versions.Single(v => v.Version == "1.1.12");
        var predecessor = store.Versions.Single(v => v.Version == "1.1.11");
        await Assert.That(backport.ReleaseNotes).IsEqualTo("notes for 1.1.12");
        await Assert.That(store.Transitions.Select(t => (t.FromVersionId, t.ToVersionId)))
            .IsEquivalentTo([(predecessor.Id, backport.Id)]);
    }

    [Test]
    public async Task ExecuteScan_Backport_ReachesTheWriterAsATransitionButNotAsAScanDelta()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        var reportWriter = new RecordingReportWriter();
        var scanner = new FakeIntegrationScanner().WithBackports(Backport("1.1.12", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target!.Id);

        var context = reportWriter.LastContext!;
        await Assert.That(context.HasTransitions).IsTrue();
        await Assert.That(context.VersionDeltas).IsEmpty()
            .Because("the planner reads a scan delta as above the floor, and the stored span already carries the backport's row");
        await Assert.That(context.VersionToTransitionId.Keys).IsEquivalentTo(["1.1.12"]);
    }

    [Test]
    public async Task ExecuteScan_BackportAProjectRuns_TellsTheHooksOnceItsRowIsHeld()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        store.Target = store.Target! with { RunVersions = ["1.1.12"] };
        var hook = new RecordingHook(store);
        var scanner = new FakeIntegrationScanner()
            .WithBackports(Backport("1.1.12", from: "1.1.11"), Backport("1.1.13", from: "1.1.12"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new() { RunVersionsRecordedHooks = [hook] })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(hook.Recorded).IsEquivalentTo(["1.1.12"])
            .Because("a backport is no longer a candidate, so the run-version catch-up never sees it");
        await Assert.That(hook.RowsHeldWhenTold).IsTrue();
    }

    [Test]
    public async Task ExecuteScan_BackportNoProjectRuns_TellsTheHooksNothing()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        store.Target = store.Target! with { RunVersions = ["4.0.1"] };
        var hook = new RecordingHook(store);
        var scanner = new FakeIntegrationScanner().WithBackports(Backport("1.1.12", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new() { RunVersionsRecordedHooks = [hook] })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(hook.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ExecuteScan_BackportAProjectRunsInAnotherCase_TellsTheHooksTheRegistrysSpelling()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        store.Target = store.Target! with { RunVersions = ["1.1.12-RC.1"] };
        var hook = new RecordingHook(store);
        var scanner = new FakeIntegrationScanner().WithBackports(Backport("1.1.12-rc.1", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, steps: new() { RunVersionsRecordedHooks = [hook] })
            .ExecuteScanAsync(store.Target!.Id);

        await Assert.That(hook.Recorded).IsEquivalentTo(["1.1.12-rc.1"])
            .Because("a manifest's spelling need not be the registry's, and the run-version catch-up matches them the same way");
    }

    [Test]
    public async Task ExecuteScan_HeldVersionTheRegistryDropped_IsRemovedBesideABackport()
    {
        var store = StoreHolding("1.0.0", "1.1.11", "4.0.1");
        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("1.1.11"), Candidate("4.0.1"))
            .WithBackports(Backport("1.1.12", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf("1.0.0")).IsEqualTo(RegistryStanding.Removed);
        await Assert.That(StandingOf("1.1.12")).IsNotEqualTo(RegistryStanding.Removed);

        RegistryStanding? StandingOf(string version) =>
            store.Versions.Single(v => v.Version == version).Metadata is { } metadata
                ? RegistryStandingBag.Of(JsonNode.Parse(metadata)!.AsObject())
                : null;
    }

    [Test]
    public async Task ExecuteScan_BackportBesideANewVersion_LeavesTheNewVersionChainedFromTheFloor()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        var reportWriter = new RecordingReportWriter();
        var scanner = FakeIntegrationScanner.Returning(New("4.1.0"))
            .WithBackports(Backport("1.1.12", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target!.Id);

        var id = store.Versions.ToDictionary(v => v.Version, v => v.Id);
        await Assert.That(store.Transitions.Select(t => (t.FromVersionId, t.ToVersionId)))
            .IsEquivalentTo([(id["4.0.1"], id["4.1.0"]), (id["1.1.11"], id["1.1.12"])]);
        await Assert.That(reportWriter.LastContext!.VersionDeltas.Select(d => d.VersionString)).IsEquivalentTo(["4.1.0"]);
    }

    [Test]
    public async Task ExecuteScan_SameBackportTwiceInOneScan_WritesOneTransition()
    {
        var store = StoreHolding("1.1.11", "4.0.1");
        var scanner = new FakeIntegrationScanner()
            .WithBackports(Backport("1.1.12", from: "1.1.11"), Backport("1.1.12", from: "1.1.11"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Transitions).Count().IsEqualTo(1);
    }

    private sealed class RecordingHook(InMemoryScanStore store) : IRunVersionsRecordedHook
    {
        public List<string> Recorded { get; } = [];

        public bool RowsHeldWhenTold { get; private set; }

        public int Calls { get; private set; }

        public Task OnRecordedAsync(Guid integrationId, IReadOnlyList<string> versions, CancellationToken ct)
        {
            Calls++;
            Recorded.AddRange(versions);
            RowsHeldWhenTold = versions.All(v => store.Versions.Any(row => row.Version == v));
            return Task.CompletedTask;
        }
    }
}
