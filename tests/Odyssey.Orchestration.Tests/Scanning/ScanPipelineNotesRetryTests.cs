using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// A stored version whose notes are still empty is enriched again by a later scan, and what that finds
/// fills the row.
/// </summary>
public sealed class ScanPipelineNotesRetryTests
{
    private static ScanSourceState Source() =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.NuGet,
            Ecosystem = "nuget",
            Url = "https://api.nuget.org/v3/index.json",
            CredentialError = string.Empty,
            FailureCount = 0,
            Status = ScanSourceStatus.Active,
        };

    private static InMemoryScanStore Store(params (string Version, string Notes)[] versions) =>
        Store([.. versions.Select(v => (v.Version, v.Notes, EnrichmentKind.Unspecified))]);

    private static InMemoryScanStore Store(params (string Version, string Notes, EnrichmentKind Kind)[] versions)
    {
        var store = new InMemoryScanStore
        {
            Target = new(Guid.NewGuid(), "Newtonsoft.Json", "nuget", "Newtonsoft.Json", "1.0.0", [Source()]),
        };
        foreach (var (version, notes, kind) in versions)
        {
            store.Versions.Add(new IntegrationVersion(
                Guid.CreateVersion7(), version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), notes,
                """{"npm":{"isDeprecated":false}}""")
            { ReleaseNotesKind = kind });
        }

        return store;
    }

    private static string NotesOf(InMemoryScanStore store, string version) =>
        store.Versions.Single(v => v.Version == version).ReleaseNotes;

    [Test]
    public async Task ExecuteScan_AStoredVersionWithEmptyNotes_StoresWhatTheRetryFound()
    {
        var store = Store(("1.0.0", ""));
        var scanner = new FakeIntegrationScanner()
            .WithRecoveredEnrichments("1.0.0", new VersionEnrichment(ScanSourceType.Changelog, "late notes"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes.Keys).IsEquivalentTo(["1.0.0"]);
        await Assert.That(NotesOf(store, "1.0.0")).IsEqualTo("late notes");
    }

    [Test]
    public async Task ExecuteScan_AStoredVersionWithEmptyNotes_IsAskedForWithItsStoredPublishDate()
    {
        var store = Store(("1.0.0", ""));
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes["1.0.0"])
            .IsEqualTo(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc))
            .Because("the retry window needs the publish date, which the store keeps and the detector may not list again");
    }

    [Test]
    public async Task ExecuteScan_AStoredChangelogSection_IsNotAskedForAgain()
    {
        var store = Store(("1.0.0", "notes", EnrichmentKind.ChangelogSection));
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_MoreVersionsAwaitingNotesThanTheCap_AsksForTwenty()
    {
        var store = Store([.. Enumerable.Range(0, 25).Select(i => ($"1.0.{i}", ""))]);
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes.Count).IsEqualTo(20);
    }

    [Test]
    public async Task ExecuteScan_ASecondScanOverTheCap_AsksForTheVersionsTheFirstLeftOut()
    {
        var store = Store([.. Enumerable.Range(0, 25).Select(i => ($"1.0.{i}", ""))]);
        var scanner = new FakeIntegrationScanner();
        var pipeline = ScanPipelineBuilder.BuildPipeline(store, scanner);

        await pipeline.ExecuteScanAsync(store.Target!.Id);
        await pipeline.ExecuteScanAsync(store.Target!.Id);

        string[] leftOut = ["1.0.20", "1.0.21", "1.0.22", "1.0.23", "1.0.24"];
        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes.Keys.Intersect(leftOut)).IsEquivalentTo(leftOut);
    }

    [Test]
    public async Task ExecuteScan_SeveralRecoveredEnrichments_StoresTheHighestRankedNonBlankOne()
    {
        var store = Store(("1.0.0", ""));
        var scanner = new FakeIntegrationScanner().WithRecoveredEnrichments(
            "1.0.0",
            new VersionEnrichment(ScanSourceType.NuGet, "publisher boilerplate", Kind: EnrichmentKind.RegistryMetadata),
            new VersionEnrichment(ScanSourceType.GitHubReleases, "  ", Kind: EnrichmentKind.PublishedRelease),
            new VersionEnrichment(ScanSourceType.Changelog, "the changelog entry", Kind: EnrichmentKind.ChangelogSection));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(NotesOf(store, "1.0.0")).IsEqualTo("the changelog entry")
            .Because("it is the same choice the insert makes: by kind, with blank text never a winner");
    }

    [Test]
    public async Task ExecuteScan_OnlyBlankTextRecovered_LeavesTheRowAlone()
    {
        var store = Store(("1.0.0", ""));
        var scanner = new FakeIntegrationScanner()
            .WithRecoveredEnrichments("1.0.0", new VersionEnrichment(ScanSourceType.Changelog, "   "));
        var reporter = Substitute.For<IScanProgressReporter>();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id, reporter);

        await Assert.That(NotesOf(store, "1.0.0")).IsEmpty();
        await reporter.DidNotReceive()
            .ReportNotesImprovedAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_AVersionRestatedAndRecovered_GetsBoth()
    {
        var store = Store(("1.0.0", ""));
        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(new VersionInfo(
                "1.0.0", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), """{"npm":{"isDeprecated":true}}"""))
            .WithRecoveredEnrichments("1.0.0", new VersionEnrichment(ScanSourceType.Changelog, "late notes"));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var row = store.Versions.Single();
        await Assert.That(row.ReleaseNotes).IsEqualTo("late notes");
        await Assert.That(row.Metadata).Contains("\"isDeprecated\":true")
            .Because("one version can be both restated and recovered in one scan, and the stores key restatements by id");
    }

    [Test]
    public async Task ExecuteScan_RecoveredNotes_AreReportedForTheSummary()
    {
        var store = Store(("1.0.0", ""), ("1.1.0", ""));
        var scanner = new FakeIntegrationScanner()
            .WithRecoveredEnrichments("1.0.0", new VersionEnrichment(ScanSourceType.Changelog, "late notes"));
        var reporter = Substitute.For<IScanProgressReporter>();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id, reporter);

        await reporter.Received(1).ReportNotesImprovedAsync(store.Target.Id, 1, 0, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_ANewVersion_StoresTheKindAndLinkOfItsNotes()
    {
        var store = Store(("1.0.0", "notes", EnrichmentKind.ChangelogSection));
        var scanner = FakeIntegrationScanner.Returning(new VersionDelta(
            "2.0.0",
            new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc),
            [
                new VersionEnrichment(
                    ScanSourceType.Changelog, "the changelog entry", "https://example.test/changelog",
                    EnrichmentKind.ChangelogSection),
            ],
            null));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var row = store.Versions.Single(v => v.Version == "2.0.0");
        await Assert.That(row.ReleaseNotesKind).IsEqualTo(EnrichmentKind.ChangelogSection);
        await Assert.That(row.ReleaseNotesUrl).IsEqualTo("https://example.test/changelog");
    }

    [Test]
    public async Task ExecuteScan_RecoveredNotes_AreWrittenWithTheirLink()
    {
        var store = new RecordingScanStore
        {
            Target = new(Guid.NewGuid(), "Newtonsoft.Json", "nuget", "Newtonsoft.Json", "1.0.0", [Source()]),
        };
        store.Versions.Add(new IntegrationVersion(
            Guid.CreateVersion7(), "1.0.0", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), "", null));
        var scanner = new FakeIntegrationScanner().WithRecoveredEnrichments(
            "1.0.0",
            new VersionEnrichment(
                ScanSourceType.GitHubReleases, "the release", "https://example.test/release",
                EnrichmentKind.PublishedRelease));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.RestatementsWritten.Single(r => r.ReleaseNotes.Length > 0).ReleaseNotesUrl)
            .IsEqualTo("https://example.test/release");
    }

    [Test]
    public async Task ExecuteScan_AStoredRegistryBlurb_IsReplacedByAHigherKind()
    {
        var store = Store(("1.0.0", "publisher boilerplate", EnrichmentKind.RegistryMetadata));
        var scanner = new FakeIntegrationScanner().WithRecoveredEnrichments(
            "1.0.0", new VersionEnrichment(ScanSourceType.GitHubReleases, "the release", Kind: EnrichmentKind.PublishedRelease));
        var reporter = Substitute.For<IScanProgressReporter>();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id, reporter);

        var row = store.Versions.Single();
        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes.Keys).IsEquivalentTo(["1.0.0"])
            .Because("a registry blurb stored while the better source was parked is not empty, but is still upgraded");
        await Assert.That(row.ReleaseNotes).IsEqualTo("the release");
        await Assert.That(row.ReleaseNotesKind).IsEqualTo(EnrichmentKind.PublishedRelease);
        await reporter.Received(1).ReportNotesImprovedAsync(store.Target.Id, 0, 1, Arg.Any<CancellationToken>());
    }

    [Test]
    [Arguments(EnrichmentKind.ChangelogSection)]
    [Arguments(EnrichmentKind.PublishedRelease)]
    public async Task ExecuteScan_AVersionWithNotesOfItsOwn_IsNotRetried(EnrichmentKind kind)
    {
        var store = Store(("1.0.0", "its own notes", kind));
        var scanner = new FakeIntegrationScanner();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(scanner.LastRequest!.VersionsAwaitingNotes).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_RetriedNotes_AreCountedByResult()
    {
        var store = Store(
            ("1.0.0", "", EnrichmentKind.Unspecified),
            ("1.1.0", "publisher boilerplate", EnrichmentKind.RegistryMetadata),
            ("1.2.0", "", EnrichmentKind.Unspecified));
        var scanner = new FakeIntegrationScanner()
            .WithRecoveredEnrichments("1.0.0", new VersionEnrichment(ScanSourceType.Changelog, "late notes"))
            .WithRecoveredEnrichments(
                "1.1.0", new VersionEnrichment(ScanSourceType.GitHubReleases, "the release", Kind: EnrichmentKind.PublishedRelease));
        using var retried = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.VersionNotesRetried);

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var byResult = retried.GroupBy(m => m.Tag("result")).ToDictionary(g => g.Key, g => g.Sum(m => m.Value));
        await Assert.That(byResult["recovered"]).IsEqualTo(1);
        await Assert.That(byResult["upgraded"]).IsEqualTo(1);
        await Assert.That(byResult["missed"]).IsEqualTo(1);
    }

    [Test]
    public async Task ExecuteScan_AStoredRegistryBlurbRecoveredAtTheSameKind_IsLeftAlone()
    {
        var store = Store(("1.0.0", "publisher boilerplate", EnrichmentKind.RegistryMetadata));
        var scanner = new FakeIntegrationScanner().WithRecoveredEnrichments(
            "1.0.0", new VersionEnrichment(ScanSourceType.NuGet, "other boilerplate", Kind: EnrichmentKind.RegistryMetadata));
        var reporter = Substitute.For<IScanProgressReporter>();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id, reporter);

        await Assert.That(NotesOf(store, "1.0.0")).IsEqualTo("publisher boilerplate");
        await reporter.DidNotReceive()
            .ReportNotesImprovedAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteScan_NotesRecoveredAtTheSameKind_AreCountedAsMissed()
    {
        var store = Store(("1.0.0", "publisher boilerplate", EnrichmentKind.RegistryMetadata));
        var scanner = new FakeIntegrationScanner().WithRecoveredEnrichments(
            "1.0.0", new VersionEnrichment(ScanSourceType.NuGet, "other boilerplate", Kind: EnrichmentKind.RegistryMetadata));
        using var retried = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.VersionNotesRetried);

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var byResult = retried.GroupBy(m => m.Tag("result")).ToDictionary(g => g.Key, g => g.Sum(m => m.Value));
        await Assert.That(byResult["upgraded"]).IsEqualTo(0);
        await Assert.That(byResult["missed"]).IsEqualTo(1);
    }

    [Test]
    public async Task ExecuteScan_NotesRecoveredForAVersionNotAwaitingThem_AreIgnored()
    {
        var store = Store(("1.0.0", ""));
        var scanner = Substitute.For<IIntegrationScanner>();
        scanner.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns(ScanResult.Empty with
        {
            RecoveredEnrichments = new Dictionary<string, IReadOnlyList<VersionEnrichment>>
            {
                ["2.0.0"] = [new VersionEnrichment(ScanSourceType.Changelog, "notes nobody asked for")],
            },
        });

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0"]);
        await Assert.That(NotesOf(store, "1.0.0")).IsEmpty();
    }
}
