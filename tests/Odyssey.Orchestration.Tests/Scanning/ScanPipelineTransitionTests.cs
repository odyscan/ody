using System.Text.Json.Nodes;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

public sealed class ScanPipelineTransitionTests
{
    private static ScanSourceState HealthySource() =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.NuGet,
            Ecosystem = "nuget",
            Url = "https://api.nuget.org/v3/index.json",
        };

    private static ScanTarget Target(string? latestKnownVersion) =>
        new(Guid.NewGuid(), "Test", "nuget", "Test.Package", latestKnownVersion, [HealthySource()]);

    private static ScanPipeline CreatePipeline(
        IScanStore store,
        IIntegrationScanner scanner,
        IEnumerable<ITransitionEnricher>? enrichers = null,
        IEnumerable<IScanDeltaProcessor>? deltaProcessors = null) =>
        ScanPipelineBuilder.BuildPipeline(
            store, scanner, steps: new() { TransitionEnrichers = enrichers, DeltaProcessors = deltaProcessors });

    private static VersionDelta Delta(string version, JsonObject? metadata = null, DateTime? releaseDate = null) =>
        new(version, releaseDate ?? DateTime.UtcNow, [], metadata);

    [Test]
    public async Task ExecuteScan_WithNewVersions_CreatesVersionAndTransitionPerDelta()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"), Delta("2.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Count).IsEqualTo(2);
        await Assert.That(store.Transitions.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ExecuteScan_WithExistingVersion_DoesNotDuplicateVersion()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        store.Versions.Add(new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow.AddDays(-1), string.Empty, null));
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"), Delta("2.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Count).IsEqualTo(2);
        await Assert.That(store.Transitions.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ExecuteScan_WithExistingTransition_SkipsDuplicateTransition()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var existingVersion = new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow.AddDays(-1), string.Empty, null);
        store.Versions.Add(existingVersion);
        store.Transitions.Add(new VersionTransition
        {
            Id = Guid.NewGuid(),
            FromVersionId = store.LatestKnownVersionId,
            ToVersionId = existingVersion.Id,
        });
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Count).IsEqualTo(1);
        await Assert.That(store.Transitions.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ExecuteScan_WithoutDirective_LeavesHasBreakingChangesFalse()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions[0].HasBreakingChanges).IsFalse();
    }

    [Test]
    public async Task ExecuteScan_WithMultipleDeltas_ChainsTransitionsInOrder()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"), Delta("2.0.0"), Delta("3.0.0"));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions.Count).IsEqualTo(3);
        await Assert.That(store.Versions.Count).IsEqualTo(3);
        await Assert.That(store.Transitions[0].FromVersionId).IsEqualTo(store.LatestKnownVersionId);
        await Assert.That(store.Transitions[0].ToVersionId).IsEqualTo(store.Versions[0].Id);
        await Assert.That(store.Transitions[1].FromVersionId).IsEqualTo(store.Versions[0].Id);
        await Assert.That(store.Transitions[1].ToVersionId).IsEqualTo(store.Versions[1].Id);
        await Assert.That(store.Transitions[2].FromVersionId).IsEqualTo(store.Versions[1].Id);
        await Assert.That(store.Transitions[2].ToVersionId).IsEqualTo(store.Versions[2].Id);
    }

    [Test]
    public async Task ExecuteScan_RunsEveryEnricherOnEachNewTransition()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"), Delta("2.0.0"));
        var enricher = new RecordingTransitionEnricher();

        await CreatePipeline(store, scanner, [enricher]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(enricher.EnrichedTransitions.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ExecuteScan_EnricherFlagsBreakingChange_PersistedTransitionReflectsIt()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        var enricher = new RecordingTransitionEnricher(t => t.HasBreakingChanges = true);

        await CreatePipeline(store, scanner, [enricher]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions[0].HasBreakingChanges).IsTrue();
    }

    [Test]
    public async Task ExecuteScan_WithMinReleaseDate_StoresNoDate()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0", releaseDate: DateTime.MinValue));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Count).IsEqualTo(1);
        await Assert.That(store.Versions[0].ReleasedAt).IsNull();
    }

    [Test]
    public async Task ExecuteScan_WithAReleaseDate_StoresThatDate()
    {
        var released = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0", releaseDate: released));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions.Single().ReleasedAt).IsEqualTo(released);
    }

    [Test]
    public async Task ExecuteScan_EnricherReadingTheFromVersionsMetadata_GetsItFromThisScanOrTheStore()
    {
        var store = new InMemoryScanStore { Target = Target("1.0.0") };
        var floor = new IntegrationVersion(
            Guid.NewGuid(), "1.0.0", DateTime.UtcNow.AddDays(-1), string.Empty, """{"from":"store"}""");
        store.Versions.Add(floor);
        var scanner = FakeIntegrationScanner.Returning(
            Delta("2.0.0", new JsonObject { ["from"] = "scan" }), Delta("3.0.0"));
        var enricher = new FromMetadataRecordingEnricher();

        await CreatePipeline(store, scanner, [enricher]).ExecuteScanAsync(store.Target.Id);

        var twoId = store.Versions.Single(v => v.Version == "2.0.0").Id;
        await Assert.That(FromOf(enricher.FromMetadata[floor.Id])).IsEqualTo("store")
            .Because("the floor's row is from an earlier scan, so it is read from the store; 2.0.0's row is not saved yet");
        await Assert.That(FromOf(enricher.FromMetadata[twoId])).IsEqualTo("scan");

        static string? FromOf(string? metadata) => JsonNode.Parse(metadata!)!["from"]!.GetValue<string>();
    }

    [Test]
    public async Task ExecuteScan_DeltaProcessorRewritesVersion_PersistsTheRewrittenVersion()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"));
        var processor = new StubDeltaProcessor(d => d with { VersionString = "v1/" + d.VersionString });

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Versions[0].Version).IsEqualTo("v1/1.0.0");
    }

    [Test]
    public async Task ExecuteScan_DeltaProcessorDirective_AppliesBreakingAndTransitionMetadata()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        var overlay = new JsonObject { ["ns"] = new JsonObject { ["flag"] = true } };
        var processor = new StubDeltaProcessor(d => d with
        {
            TransitionDirective = new TransitionDirective(ForceBreaking: true, TransitionMetadata: overlay),
        });

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions[0].HasBreakingChanges).IsTrue();
        await Assert.That(store.Transitions[0].Metadata).Contains("\"flag\":true");
    }

    [Test]
    public async Task ExecuteScan_DirectiveOnExistingTransition_DoesNotApplyBreaking()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var existingVersion = new IntegrationVersion(Guid.NewGuid(), "2.0.0", DateTime.UtcNow.AddDays(-1), string.Empty, null);
        store.Versions.Add(existingVersion);
        store.Transitions.Add(new VersionTransition
        {
            Id = Guid.NewGuid(),
            FromVersionId = store.LatestKnownVersionId,
            ToVersionId = existingVersion.Id,
            HasBreakingChanges = false,
        });
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0"));
        var processor = new StubDeltaProcessor(d => d with
        {
            TransitionDirective = new TransitionDirective(ForceBreaking: true, TransitionMetadata: null),
        });

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions.Count).IsEqualTo(1);
        await Assert.That(store.Transitions[0].HasBreakingChanges).IsFalse()
            .Because("the transition already exists, so the directive must neither flip it to breaking nor add another");
    }

    [Test]
    public async Task ExecuteScan_DirectiveWithNullTransitionMetadata_FallsBackToDeltaMetadata()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0", new JsonObject { ["origin"] = "detector" }));
        var processor = new StubDeltaProcessor(d => d with
        {
            TransitionDirective = new TransitionDirective(ForceBreaking: true, TransitionMetadata: null),
        });

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions[0].HasBreakingChanges).IsTrue();
        await Assert.That(store.Transitions[0].Metadata).Contains("origin")
            .Because("a null overlay leaves the pipeline to store the delta's own metadata on the transition");
    }

    [Test]
    public async Task ExecuteScan_DeltaProcessorDirective_LeavesPersistedVersionMetadataUntouched()
    {
        var store = new InMemoryScanStore { Target = Target("0.9.0") };
        var scanner = FakeIntegrationScanner.Returning(Delta("2.0.0", new JsonObject { ["origin"] = "detector" }));
        var overlay = new JsonObject { ["ns"] = new JsonObject { ["flag"] = true } };
        var processor = new StubDeltaProcessor(d => d with
        {
            TransitionDirective = new TransitionDirective(ForceBreaking: true, TransitionMetadata: overlay),
        });

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions[0].Metadata).Contains("\"flag\":true");
        await Assert.That(store.Versions[0].Metadata).Contains("origin");
        await Assert.That(store.Versions[0].Metadata!.Contains("flag")).IsFalse()
            .Because("the overlay rides onto the transition only; the persisted version keeps the delta's own metadata");
    }

    [Test]
    public async Task ExecuteScan_DirectiveFromVersion_ChainsFromThatVersionAndLeavesTheChainAlone()
    {
        var store = new InMemoryScanStore { Target = Target("2.0.0") };
        var streamBaseline = new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow.AddDays(-1), string.Empty, null);
        store.Versions.Add(streamBaseline);
        var scanner = FakeIntegrationScanner.Returning(Delta("1.1.0"), Delta("3.0.0"));
        var processor = new StubDeltaProcessor(d => d.VersionString == "1.1.0"
            ? d with { TransitionDirective = new TransitionDirective(false, null) { FromVersion = "1.0.0" } }
            : d);

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        var toVersion = store.Versions.ToDictionary(v => v.Id, v => v.Version);
        var edges = store.Transitions.Select(t => (t.FromVersionId, toVersion[t.ToVersionId])).ToList();
        await Assert.That(edges).IsEquivalentTo(new[]
        {
            (streamBaseline.Id, "1.1.0"),
            (store.LatestKnownVersionId, "3.0.0"),
        })
            .Because("1.1.0 continues its own stream, and 3.0.0 still chains from the floor");
    }

    [Test]
    public async Task ExecuteScan_SourceBaseline_ReachesTheScanRequest()
    {
        var store = new InMemoryScanStore { Target = Target("2.0.0") };
        var baseline = new SourceBaseline("1.0.0");
        store.Target.Sources[0].Baseline = baseline;
        var scanner = new FakeIntegrationScanner();

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target.Id);

        await Assert.That(scanner.LastRequest!.Sources[0].Baseline).IsEqualTo(baseline);
    }

    [Test]
    public async Task ExecuteScan_DirectiveFromItsOwnVersion_CreatesNoTransition()
    {
        var store = new InMemoryScanStore { Target = Target("2.0.0") };
        store.Versions.Add(new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow.AddDays(-1), string.Empty, null));
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"));
        var processor = new StubDeltaProcessor(d =>
            d with { TransitionDirective = new TransitionDirective(false, null) { FromVersion = "1.0.0" } });

        await CreatePipeline(store, scanner, deltaProcessors: [processor]).ExecuteScanAsync(store.Target.Id);

        await Assert.That(store.Transitions).IsEmpty();
    }

    private sealed class FromMetadataRecordingEnricher : ITransitionEnricher
    {
        public Dictionary<Guid, string?> FromMetadata { get; } = [];

        public async Task EnrichAsync(
            VersionTransition transition, JsonObject? deltaMetadata, ITransitionContext context, CancellationToken ct) =>
            FromMetadata[transition.FromVersionId] = await context.GetFromVersionMetadataAsync(transition.FromVersionId, ct);
    }

    private sealed class StubDeltaProcessor(Func<VersionDelta, VersionDelta> map) : IScanDeltaProcessor
    {
        public Task<IReadOnlyList<VersionDelta>> ProcessAsync(
            ScanDeltaContext context, IReadOnlyList<VersionDelta> deltas, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<VersionDelta>>([.. deltas.Select(map)]);
    }
}
