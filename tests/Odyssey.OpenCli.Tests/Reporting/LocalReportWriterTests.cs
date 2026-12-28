using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Digest;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// The update row a scan with new versions writes: its versions, its key, what it supersedes and what it counts.
/// </summary>
public sealed class LocalReportWriterTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_UpdateAcrossAMajor_KeepsTheGuideForIt()
    {
        var guide = new MigrationGuide(13, "https://github.com/AutoMapper/AutoMapper/blob/HEAD/docs/source/13.0-Upgrade-Guide.md");

        var row = await MajorUpdateWithGuideAsync(guide);

        await Assert.That(row.Content.MigrationGuides).IsEquivalentTo([guide])
            .Because("the kept listing names the crossed major's guide, so no lookup is sent");
    }

    [Test]
    [Arguments(13, Severity.High, "the maintainers wrote a guide for this major, so moving to it takes work")]
    [Arguments(null, Severity.Medium, "a guide that names no major may be about an older one")]
    public async Task WriteReportsAsync_MajorWhoseNotesShowNoBreak_IsGradedByItsGuide(
        int? major, Severity expected, string because)
    {
        var row = await MajorUpdateWithGuideAsync(new MigrationGuide(major, "https://example.test/guide.md"));

        await Assert.That(row.Content.MigrationGuides).Count().IsEqualTo(1);
        await Assert.That(row.Content.Report.Severity).IsEqualTo(expected).Because(because);
    }

    [Test]
    public async Task WriteReportsAsync_MajorWhoseGuideNobodyCouldLookFor_StaysHigh()
    {
        var row = await MajorUpdateWithGuideAsync(guide: null);

        await Assert.That(row.Content.MigrationGuides).IsEmpty();
        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.High)
            .Because("Medium means ody was able to look");
    }

    /// <summary>
    /// The row of an update from 12.0.1 to 13.0.0, whose repository has <paramref name="guide"/>, or is not listed
    /// when that is null because the scan is offline.
    /// </summary>
    private async Task<ChangeReportRecord> MajorUpdateWithGuideAsync(MigrationGuide? guide)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "AutoMapper", "12.0.1", "src/App.csproj");
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, "https://api.github.com/repos/AutoMapper/AutoMapper/releases", "GitHub Releases", "", false)],
            DateTime.UtcNow, CancellationToken.None);
        if (guide is not null)
        {
            await new MigrationGuideStore(_fixture.Connection).SaveAsync(
                new GitHubRepo("AutoMapper", "AutoMapper"), new KeptMigrationGuides(DateTime.UtcNow, new MigrationGuideListing([guide], [])), CancellationToken.None);
        }

        var delta = new VersionDelta(
            "13.0.0", new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc),
            [new VersionEnrichment(ScanSourceType.GitHubReleases, "- Added faster mapping.")], Metadata: null);

        await _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(
            ReportContexts.WithTransitions(
                entry.Id,
                latestKnownVersion: "12.0.1",
                versionDeltas: [delta],
                versionToTransitionId: new Dictionary<string, Guid> { ["13.0.0"] = Guid.NewGuid() }) with
            {
                Online = guide is not null,
            },
            CancellationToken.None);

        return (await _fixture.RowsAsync(entry.Id)).Single();
    }

    [Test]
    public async Task WriteReportsAsync_WithNewTransition_WritesRowAndReturnsOne()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "FluentValidation", "12.1.1", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "12.1.1",
            versionDeltas: new[]
            {
                new VersionDelta(
                    "12.3.0",
                    new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc),
                    new[] { new VersionEnrichment(ScanSourceType.NuGet, "Added Validator-level NotEmpty rules.") },
                    Metadata: null),
            },
            versionToTransitionId: new Dictionary<string, Guid> { ["12.3.0"] = Guid.NewGuid() });

        var written = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(written.Written).IsEqualTo(1);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FromVersion).IsEqualTo("12.1.1");
        await Assert.That(row.ToVersion).IsEqualTo("12.3.0");
        await Assert.That(row.IsSuppressed).IsFalse();

        var markdown = row.ToMarkdown();
        await Assert.That(markdown).Contains("# nuget · FluentValidation");
        await Assert.That(markdown).Contains("12.1.1 → 12.3.0");
        await Assert.That(markdown).Contains("**Declared in:** src/App.csproj");
    }

    [Test]
    public async Task WriteReportsAsync_BreakOnlyInTheSecondSource_IsOnItsVersionInTheStoredDigest()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "express", "4.21.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        VersionEnrichment[] notes =
        [
            new(ScanSourceType.GitHubReleases, "* feat: support promises", Kind: EnrichmentKind.PublishedRelease),
            new(ScanSourceType.Changelog, "### Removed\n- The old router", Kind: EnrichmentKind.ChangelogSection),
        ];

        await writer.WriteReportsAsync(
            ReportContexts.WithTransitions(
                entry.Id,
                "4.21.0",
                [new VersionDelta("5.0.0", DateTime.UtcNow, notes, null), new VersionDelta("5.0.1", DateTime.UtcNow, [], null)],
                new Dictionary<string, Guid> { ["5.0.0"] = Guid.NewGuid(), ["5.0.1"] = Guid.NewGuid() }),
            CancellationToken.None);

        var digest = (await _fixture.RowsAsync(entry.Id)).Single().Digest();
        await Assert.That(digest.BreakingChanges).IsEquivalentTo([new DigestEntry("5.0.0", "The old router")]);
    }

    [Test]
    public async Task WriteReportsAsync_BreakOnlyInRegistryNotes_IsNotAddedToTheReleasesNotes()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Bogus", "35.5.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        VersionEnrichment[] notes =
        [
            new(ScanSourceType.NuGet, "## v35.5.1\n- Fix\n## v1.0.0\n### Removed\n- The old API", Kind: EnrichmentKind.RegistryMetadata),
            new(ScanSourceType.GitHubReleases, "* feat: new locale", Kind: EnrichmentKind.PublishedRelease),
        ];

        await writer.WriteReportsAsync(
            ReportContexts.WithTransitions(
                entry.Id, "35.5.0", [new VersionDelta("35.5.1", DateTime.UtcNow, notes, null)],
                new Dictionary<string, Guid> { ["35.5.1"] = Guid.NewGuid() }),
            CancellationToken.None);

        var report = (await _fixture.RowsAsync(entry.Id)).Single().Content.Report;
        await Assert.That(report.Metadata.BreakingChanges).IsEmpty();
        await Assert.That(report.Severity).IsEqualTo(Severity.Low);
    }

    [Test]
    public async Task WriteReportsAsync_StoredCommonJsBaseline_ListsTheEsModuleSwitchAndGradesCritical()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "chalk", "4.1.2", "package.json");
        await _fixture.Versions.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [new IntegrationVersion(Guid.CreateVersion7(), "4.1.2", DateTime.UtcNow, string.Empty,
                """{"npm":{"hasTypes":true,"license":"MIT"}}""")],
            [],
            CancellationToken.None);
        var generator = new RuleBasedReportGenerator(
            NullLogger<RuleBasedReportGenerator>.Instance, [new NpmVersionMetadataComparer()]);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean, generator);
        var target = new JsonObject
        {
            ["npm"] = new JsonObject { ["hasTypes"] = true, ["license"] = "MIT", ["moduleType"] = "module" },
        };

        await writer.WriteReportsAsync(
            ReportContexts.WithTransitions(
                entry.Id,
                "4.1.2",
                [new VersionDelta("4.1.3", DateTime.UtcNow, [], target)],
                new Dictionary<string, Guid> { ["4.1.3"] = Guid.NewGuid() }),
            CancellationToken.None);

        var report = (await _fixture.RowsAsync(entry.Id)).Single().Content.Report;
        await Assert.That(report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(report.Metadata.BreakingChanges.Single()).Contains("CommonJS to ES modules");
    }

    [Test]
    public async Task WriteReportsAsync_TwoConsecutiveCallsForSameTransition_CountsOneAndKeepsOneRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var first = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);
        var second = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(first.Written).IsEqualTo(1);
        await Assert.That(second.Written).IsEqualTo(0)
            .Because("a repeat call, such as a retry, replaces the same key and counts nothing new");
        await Assert.That(await _fixture.RowsAsync(entry.Id)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_NewerVersionOnALaterScan_SupersedesTheEarlierRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);
        var second = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.6.0"), CancellationToken.None);

        await Assert.That(second.Written).IsEqualTo(1);
        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows).HasSingleItem()
            .Because("an integration has one open report, or the list would show it twice");
        await Assert.That(rows.Single().ToVersion).IsEqualTo("8.6.0");
    }

    [Test]
    public async Task WriteReportsAsync_EmptyVersionToTransitionId_ReturnsZeroAndWritesNothing()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "8.4.0",
            versionDeltas: new[]
            {
                new VersionDelta("8.3.0", DateTime.UtcNow, Array.Empty<VersionEnrichment>(), null),
            },
            versionToTransitionId: new Dictionary<string, Guid>());

        var written = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(written.Written).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_UnknownIntegrationId_ReturnsZero()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var written = await writer.WriteReportsAsync(
            SingleDeltaContext(Guid.NewGuid(), "1.0.0", "1.1.0"), CancellationToken.None);

        await Assert.That(written.Written).IsEqualTo(0);
    }

    /// <summary>8.4.1 came from an earlier scan, so it is not a to-version candidate.</summary>
    [Test]
    public async Task WriteReportsAsync_PicksLatestNewVersionAsToVersion_AndIgnoresAlreadyPersistedDeltas()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "8.4.0",
            versionDeltas: new[]
            {
                new VersionDelta("8.4.1", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), Array.Empty<VersionEnrichment>(), null),
                new VersionDelta("8.5.0", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), Array.Empty<VersionEnrichment>(), null),
                new VersionDelta("8.6.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), Array.Empty<VersionEnrichment>(), null),
            },
            versionToTransitionId: new Dictionary<string, Guid>
            {
                ["8.5.0"] = Guid.NewGuid(),
                ["8.6.0"] = Guid.NewGuid(),
            });

        var written = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(written.Written).IsEqualTo(1);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.6.0");
    }

    [Test]
    public async Task WriteReportsAsync_MultipleNewVersions_RollsUpIntermediateSectionsIntoSingleReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "8.4.0",
            versionDeltas: new[]
            {
                new VersionDelta(
                    "8.5.0",
                    new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    new[] { new VersionEnrichment(ScanSourceType.NuGet, "feat: ResiliencePipeline timeouts.") },
                    null),
                new VersionDelta(
                    "8.6.0",
                    new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                    new[] { new VersionEnrichment(ScanSourceType.NuGet, "fix: rate limiter regression.") },
                    null),
                new VersionDelta(
                    "8.7.0",
                    new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                    new[] { new VersionEnrichment(ScanSourceType.NuGet, "feat: hedging strategy.") },
                    null),
            },
            versionToTransitionId: new Dictionary<string, Guid>
            {
                ["8.5.0"] = Guid.NewGuid(),
                ["8.6.0"] = Guid.NewGuid(),
                ["8.7.0"] = Guid.NewGuid(),
            });

        var written = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(written.Written).IsEqualTo(1);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.7.0");

        var markdown = row.ToMarkdown();
        await Assert.That(markdown).Contains("## Versions in this upgrade")
            .Because("the rendering input survives the JSON round trip through the row");
        await Assert.That(markdown).Contains("### 8.5.0");
        await Assert.That(markdown).Contains("### 8.6.0");
        await Assert.That(markdown).Contains("### 8.7.0");
        await Assert.That(markdown).Contains("feat: ResiliencePipeline timeouts.");
        await Assert.That(markdown).Contains("fix: rate limiter regression.");
        await Assert.That(markdown).Contains("feat: hedging strategy.");
    }

    [Test]
    public async Task WriteReportsAsync_VersionWithNoNotes_KeepsWhyThroughTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "TUnit", "1.0.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "1.0.0",
            versionDeltas: new[]
            {
                new VersionDelta("1.1.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [], null)
                {
                    NoNotesReason = "github-releases: rate-limited",
                },
                new VersionDelta(
                    "1.2.0",
                    new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                    new[] { new VersionEnrichment(ScanSourceType.GitHubReleases, "fix: null guard.") },
                    null),
            },
            versionToTransitionId: new Dictionary<string, Guid>
            {
                ["1.1.0"] = Guid.NewGuid(),
                ["1.2.0"] = Guid.NewGuid(),
            });

        await writer.WriteReportsAsync(context, CancellationToken.None);

        var markdown = (await _fixture.RowsAsync(entry.Id)).Single().ToMarkdown();
        await Assert.That(markdown).Contains("No release notes. github-releases: rate-limited.");
    }

    [Test]
    public async Task WriteReportsAsync_VersionWithANotesLink_KeepsItThroughTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "TUnit", "1.0.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "1.0.0",
            versionDeltas: new[]
            {
                new VersionDelta(
                    "1.1.0",
                    new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    new[]
                    {
                        new VersionEnrichment(
                            ScanSourceType.GitHubReleases, "fix: null guard.", "https://example.test/1.1.0"),
                    },
                    null),
            },
            versionToTransitionId: new Dictionary<string, Guid> { ["1.1.0"] = Guid.NewGuid() });

        await writer.WriteReportsAsync(context, CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToMarkdown()).Contains("Release notes: `https://example.test/1.1.0`");
        await Assert.That(row.Content.Report.Metadata.Versions.Single().NotesUrl)
            .IsEqualTo("https://example.test/1.1.0");
    }

    [Test]
    public async Task WriteReportsAsync_VersionWithReleaseAndChangelog_ReportsOnlyTheRelease()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync(NpmEcosystem.Key, "commander", "13.1.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        VersionEnrichment[] BothSources(string release, string changelog) =>
        [
            new(ScanSourceType.Changelog, changelog, Kind: EnrichmentKind.ChangelogSection),
            new(ScanSourceType.GitHubReleases, release, Kind: EnrichmentKind.PublishedRelease),
        ];

        var context = ReportContexts.WithTransitions(
            entry.Id,
            latestKnownVersion: "13.1.0",
            versionDeltas: new[]
            {
                new VersionDelta(
                    "14.0.0",
                    new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    BothSources(
                        "### Deprecated\n- `cmd.storeOptionsAsProperties()` (@abe)",
                        "### Deprecated\n- `cmd.storeOptionsAsProperties()` ([@abe])"),
                    null),
                new VersionDelta(
                    "15.0.0",
                    new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                    BothSources(
                        "### Added\n- `cmd.helpGroup()` (@abe)",
                        "### Added\n- `cmd.helpGroup()` ([@abe])"),
                    null),
            },
            versionToTransitionId: new Dictionary<string, Guid>
            {
                ["14.0.0"] = Guid.NewGuid(),
                ["15.0.0"] = Guid.NewGuid(),
            });

        await writer.WriteReportsAsync(context, CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        var metadata = row.Content.Report.Metadata;
        await Assert.That(metadata.Deprecations).IsEquivalentTo(["`cmd.storeOptionsAsProperties()` (@abe)"])
            .Because("a version's sources repeat the same items, so a report reads only the best that has any");
        await Assert.That(metadata.NewFeatures).IsEquivalentTo(["`cmd.helpGroup()` (@abe)"]);
        var excerptsPerVersion = row.Content.IntermediateVersions.Select(v => v.ChangelogExcerpts.Count);
        await Assert.That(excerptsPerVersion).IsEquivalentTo([1, 1])
            .Because("each version lists only the notes it keeps");
        await Assert.That(row.ToMarkdown()).DoesNotContain(@"\-")
            .Because("the report writes its own list marker, not the source's escaped one");
    }

    [Test]
    public async Task WriteReportsAsync_OnlyABackportsTransition_StillWritesTheCurrentVersionReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([new SecurityAdvisory("X", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);
        var backportOnly = ReportContexts.WithTransitions(
            entry.Id, "8.4.0", versionDeltas: [], versionToTransitionId: new Dictionary<string, Guid> { ["7.9.1"] = Guid.NewGuid() });

        var result = await writer.WriteReportsAsync(backportOnly, CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(1);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsCurrentVersionReport).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_CancelledMidWrite_LeavesNoRowBehind()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        using var cts = new CancellationTokenSource();
        var writer = _fixture.CreateWriter(
            FakeSecurityAdvisoryProvider.Clean, new CancellingReportGenerator(_fixture.Generator, cts));

        await Assert.That(async () => await writer.WriteReportsAsync(
                SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_NullContext_Throws()
    {
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await Assert.That(async () => await writer.WriteReportsAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task WriteReportsAsync_BlankBaseline_WritesTheUpdateFromUnknown()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, " ", "8.5.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FromVersion).IsEqualTo("unknown");
        await Assert.That(row.ToVersion).IsEqualTo("8.5.0");
        await Assert.That(row.Content.HasUnreadCompareLink).IsFalse();
        await Assert.That(_fixture.CompareLinks.Asked).IsEmpty().Because("there is no version to compare from");
    }

    [Test]
    public async Task WriteReportsAsync_SeveralManifests_ListsEachPathOnceInOrdinalOrder()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/b/App.csproj");
        await _fixture.LocalStore.ReplaceOccurrencesAsync(entry.Id,
        [
            new OccurrenceRecord { IntegrationId = entry.Id, ManifestPath = "src/b/App.csproj", ResolvedVersion = "8.4.0", IsFrozen = false },
            new OccurrenceRecord { IntegrationId = entry.Id, ManifestPath = "src/a/App.csproj", ResolvedVersion = "8.4.0", IsFrozen = false },
            new OccurrenceRecord { IntegrationId = entry.Id, ManifestPath = "src/b/App.csproj", ResolvedVersion = "8.4.0", IsFrozen = false },
        ], CancellationToken.None);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.Content.ManifestPaths).IsEquivalentTo(new[] { "src/a/App.csproj", "src/b/App.csproj" });
        await Assert.That(row.Content.ManifestPaths[0]).IsEqualTo("src/a/App.csproj");
    }

    /// <summary>Cancels the scan right after the report body is generated, the last step before the write.</summary>
    private sealed class CancellingReportGenerator(IReportGenerator inner, CancellationTokenSource cts) : IReportGenerator
    {
        public async Task<ChangeReportResult> GenerateAsync(ReportRequest request, CancellationToken cancellationToken)
        {
            var result = await inner.GenerateAsync(request, cancellationToken);
            await cts.CancelAsync();
            return result;
        }
    }
}
