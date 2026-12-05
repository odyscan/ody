using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// A version carries its standing in the registry. These cover a version we hold that the scan did
/// <em>not</em> find, which is concluded from the diff rather than read off a detector's answer.
/// </summary>
public sealed class ScanPipelineStandingTests
{
    private static ScanSourceState Source() =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.Npm,
            Ecosystem = "npm",
            Url = "https://registry.npmjs.org",
            CredentialError = string.Empty,
            FailureCount = 0,
            Status = ScanSourceStatus.Active,
        };

    private static ScanTarget Target(string ecosystem = "npm") =>
        new(Guid.NewGuid(), "lodash", ecosystem, "lodash", "2.0.0", [Source()]);

    private static IntegrationVersion Stored(string version, string metadata) =>
        new(Guid.CreateVersion7(), version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            "the original notes", metadata);

    private static VersionInfo Candidate(string version, RegistryStanding standing) =>
        new(version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            RegistryStandingBag.Bag(standing).ToJsonString());

    private static RegistryStanding? StandingOf(IntegrationVersion version) =>
        RegistryStandingBag.Of(JsonNode.Parse(version.Metadata!)!.AsObject());

    [Test]
    public async Task ExecuteScan_WhenTheRegistryNoLongerListsAVersionWeHold_RecordsItRemoved()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        store.Versions.Add(Stored("2.0.0", """{"npm":{"isDeprecated":false}}"""));

        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Offered));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0")))
            .IsEqualTo(RegistryStanding.Removed);
        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "2.0.0")))
            .IsEqualTo(RegistryStanding.Offered);
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanDidNotEnumerate_ConcludesNoRemoval()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        store.Versions.Add(Stored("2.0.0", """{"npm":{"isDeprecated":false}}"""));

        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Offered));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0"))).IsNull()
            .Because("a removal is concluded from silence, and a failed source, a source with no detector and a private proxy feed all report Enumerated: false");
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanFoundNothingAtAll_ConcludesNoRemoval()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        store.Versions.Add(Stored("2.0.0", """{"npm":{"isDeprecated":false}}"""));

        var scanner = new FakeIntegrationScanner().Enumerating();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Where(v => StandingOf(v) is not null)).IsEmpty()
            .Because("a whole package 404ing looks the same as a rename, a config typo or a feed outage");
    }

    [Test]
    public async Task ExecuteScan_WhenTheVersionIsAlreadyRemoved_WritesNothing()
    {
        var store = new RecordingScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"odyssey":{"standing":"removed"}}"""));
        store.Versions.Add(Stored("2.0.0", """{"odyssey":{"standing":"offered"}}"""));

        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Offered));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.RestatementsWritten).IsEmpty();
    }

    [Test]
    public async Task ExecuteScan_WhenARemovedVersionReappears_ReturnsItToOffered()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"odyssey":{"standing":"removed"}}"""));

        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("1.0.0", RegistryStanding.Offered));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0")))
            .IsEqualTo(RegistryStanding.Offered)
            .Because("an npm unpublish can be undone within 72 hours, and a passing detection gap must not mark a version removed for good");
    }

    [Test]
    public async Task ExecuteScan_RecordingARemoval_LeavesTheRestOfTheBagAlone()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":true,"license":"MIT"}}"""));
        store.Versions.Add(Stored("2.0.0", """{"npm":{"isDeprecated":false}}"""));

        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Offered));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        var removed = store.Versions.Single(v => v.Version == "1.0.0");
        var npm = JsonNode.Parse(removed.Metadata!)!.AsObject()["npm"]!.AsObject();
        await Assert.That(StandingOf(removed)).IsEqualTo(RegistryStanding.Removed);
        await Assert.That(npm["license"]!.GetValue<string>()).IsEqualTo("MIT")
            .Because("other writers share the metadata bag, so concluding a removal must not clear what they wrote");
        await Assert.That(removed.ReleaseNotes).IsEqualTo("the original notes");
    }

    [Test]
    public async Task ExecuteScan_HandsTheWriterWhatTheRegistrySaidAndWhatItDidNot()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        store.Versions.Add(Stored("2.0.0", """{"npm":{"isDeprecated":false}}"""));

        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Delisted));
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(writer.LastContext!.Standing["2.0.0"]).IsEqualTo(RegistryStanding.Delisted);
        await Assert.That(writer.LastContext!.Standing["1.0.0"]).IsEqualTo(RegistryStanding.Removed)
            .Because("the standing is handed over rather than read back from the store, because writing it may fail and the report must not fail with it");
    }

    [Test]
    public async Task ExecuteScan_WhenARemovalIsOldNews_StillTellsTheWriterTheVersionIsGone()
    {
        var store = new RecordingScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"odyssey":{"standing":"removed"}}"""));
        store.Versions.Add(Stored("2.0.0", """{"odyssey":{"standing":"offered"}}"""));

        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Offered));
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.RestatementsWritten).IsEmpty();
        await Assert.That(writer.LastContext!.Standing["1.0.0"]).IsEqualTo(RegistryStanding.Removed)
            .Because("a project that started running the version yesterday was never told, and the report is graded from what holds, not from what changed");
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanDidNotEnumerate_TellsTheWriterNothingAboutTheVersionsItMissed()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        store.Versions.Add(Stored("2.0.0", """{"npm":{"isDeprecated":false}}"""));

        var scanner = new FakeIntegrationScanner()
            .WithRestatementCandidates(Candidate("2.0.0", RegistryStanding.Offered));
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(writer.LastContext!.Standing["2.0.0"]).IsEqualTo(RegistryStanding.Offered);
        await Assert.That(writer.LastContext!.Standing.ContainsKey("1.0.0")).IsFalse()
            .Because("a scan that could not enumerate states what detectors said about the versions they returned, and nothing about the others");
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanFoundOnlyNewVersions_StillRecordsAMissingOneRemoved()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var scanner = FakeIntegrationScanner.Returning(new VersionDelta("3.0.0", DateTime.UtcNow, [], null))
            .Enumerating();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0"))).IsEqualTo(RegistryStanding.Removed)
            .Because("a new version the scan found counts as listed, so a scan with no restatement candidates still diffs");
    }

    [Test]
    public async Task ExecuteScan_WhenTheRegistryListsANuGetVersionInAnotherCase_DoesNotRecordItRemoved()
    {
        var store = new InMemoryScanStore { Target = Target("nuget") };
        store.Versions.Add(Stored("1.0.0-Beta", """{"nuget":{"isListed":true}}"""));
        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("1.0.0-beta", RegistryStanding.Offered));
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0-Beta")))
            .IsEqualTo(RegistryStanding.Offered)
            .Because("NuGet versions ignore case, so a registry that now spells a held version differently still lists it");
        await Assert.That(writer.LastContext!.Standing["1.0.0-Beta"]).IsEqualTo(RegistryStanding.Offered);
    }

    [Test]
    public async Task ExecuteScan_WhenTheScanFoundANuGetVersionInAnotherCase_DoesNotRecordItRemoved()
    {
        var store = new InMemoryScanStore { Target = Target("nuget") };
        store.Versions.Add(Stored("1.0.0-Beta", """{"nuget":{"isListed":true}}"""));
        var scanner = FakeIntegrationScanner.Returning(new VersionDelta("1.0.0-beta", DateTime.UtcNow, [], null))
            .Enumerating();
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0-Beta"))).IsNull();
        await Assert.That(writer.LastContext!.Standing.ContainsKey("1.0.0-Beta")).IsFalse();
    }

    [Test]
    public async Task ExecuteScan_WhenTheRegistryRestatesANuGetVersionInAnotherCase_RestatesTheHeldVersion()
    {
        var store = new InMemoryScanStore { Target = Target("nuget") };
        store.Versions.Add(Stored("1.0.0-Beta", """{"nuget":{"isListed":true}}"""));
        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("1.0.0-beta", RegistryStanding.Delisted));
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0-Beta")))
            .IsEqualTo(RegistryStanding.Delisted)
            .Because("the row and the report go by the spelling held, so the registry's news must reach it");
        await Assert.That(writer.LastContext!.Standing["1.0.0-Beta"]).IsEqualTo(RegistryStanding.Delisted);
    }

    [Test]
    public async Task ExecuteScan_WhenAProjectRunsAHeldNuGetVersionInAnotherCase_AddsNoSecondRow()
    {
        var store = new InMemoryScanStore { Target = Target("nuget") with { RunVersions = ["1.0.0-beta"] } };
        store.Versions.Add(Stored("1.0.0-Beta", """{"nuget":{"isListed":true}}"""));
        var scanner = new FakeIntegrationScanner()
            .Enumerating()
            .WithRestatementCandidates(Candidate("1.0.0-beta", RegistryStanding.Offered));

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(store.Versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0-Beta"]);
    }

    [Test]
    public async Task ExecuteScan_WhenTheRegistryListsAnNpmVersionOnlyInAnotherCase_RecordsItRemoved()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0-Beta", """{"npm":{"isDeprecated":false}}"""));
        var scanner = FakeIntegrationScanner.Returning(new VersionDelta("1.0.0-beta", DateTime.UtcNow, [], null))
            .Enumerating();

        await ScanPipelineBuilder.BuildPipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(StandingOf(store.Versions.Single(v => v.Version == "1.0.0-Beta")))
            .IsEqualTo(RegistryStanding.Removed)
            .Because("npm prerelease tags are case-sensitive in semver: 1.0.0-Beta and 1.0.0-beta are two versions");
    }

    [Test]
    public async Task ExecuteScan_HandsTheWriterTheStandingANewVersionAndABackportState()
    {
        var store = new InMemoryScanStore { Target = Target() };
        store.Versions.Add(Stored("1.0.0", """{"npm":{"isDeprecated":false}}"""));
        var backport = new VersionDelta("1.0.1", DateTime.UtcNow, [], RegistryStandingBag.Bag(RegistryStanding.Delisted))
        {
            TransitionDirective = new TransitionDirective(ForceBreaking: false, TransitionMetadata: null) { FromVersion = "1.0.0" },
        };
        var scanner = FakeIntegrationScanner
            .Returning(new VersionDelta("3.0.0", DateTime.UtcNow, [], RegistryStandingBag.Bag(RegistryStanding.Offered)))
            .WithBackports(backport);
        var writer = new RecordingReportWriter();

        await ScanPipelineBuilder.BuildPipeline(store, scanner, writer).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(writer.LastContext!.Standing["3.0.0"]).IsEqualTo(RegistryStanding.Offered);
        await Assert.That(writer.LastContext!.Standing["1.0.1"]).IsEqualTo(RegistryStanding.Delisted);
    }
}
