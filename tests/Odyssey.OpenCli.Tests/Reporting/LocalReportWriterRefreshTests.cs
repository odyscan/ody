using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>A rescan updates the open update report when it can read what the report's own scan could not.</summary>
public sealed class LocalReportWriterRefreshTests : IDisposable
{
    private const string From = "1.0.0";
    private const string CompareUrl = "https://github.com/test/repo/compare/v1.0.0...v2.0.0";
    private const string Removed = "### Removed\n- The old parser";
    private const string OtherRemoved = "### Removed\n- The sync API";
    private const string Added = "- Added a browser build";

    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_NotesReadAfterAnOfflineScan_UpdatesTheReport()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")) with { Online = false });

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        var row = await RowAsync(entry);
        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(row.Content.IntermediateVersions.Single().ChangelogExcerpts).IsEquivalentTo([Removed]);
        await Assert.That(row.Content.HasUnreadNotes).IsFalse();
        await Assert.That(result.Updated).IsEqualTo(1);
        await Assert.That(result.Written).IsEqualTo(0).Because("the report is not a new one");
    }

    [Test]
    public async Task WriteReportsAsync_NotesPublishedAfterTheReport_UpdatesTheReport()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")));

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        await Assert.That((await RowAsync(entry)).Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    [Arguments(EnrichmentKind.RegistryMetadata, EnrichmentKind.PublishedRelease, true, "a release beats a registry blurb")]
    [Arguments(EnrichmentKind.PublishedRelease, EnrichmentKind.PublishedRelease, false, "the maintainers only edited it")]
    [Arguments(EnrichmentKind.PublishedRelease, EnrichmentKind.ChangelogSection, false, "the release could not be read this time")]
    public async Task WriteReportsAsync_VersionHadNotes_UpdatesOnlyForABetterKind(
        EnrichmentKind before, EnrichmentKind after, bool updates, string because)
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0", Release(Added) with { Kind = before })));

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed) with { Kind = after })));

        await Assert.That(result.Updated).IsEqualTo(updates ? 1 : 0).Because(because);
        await Assert.That((await RowAsync(entry)).Content.IntermediateVersions.Single().ChangelogExcerpts.Single())
            .IsEqualTo(updates ? Removed : Added);
    }

    [Test]
    public async Task WriteReportsAsync_OneVersionGainsNotesAndAnotherLosesThem_LeavesTheReport()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0", Release(Added)), Unanswered("1.2.0")));
        var before = await RowAsync(entry);

        var result = await WriteAsync(Rescan(entry, Unanswered("1.1.0"), Version("1.2.0", Release(Removed))));

        await Assert.That((await RowAsync(entry)).GeneratedAt).IsEqualTo(before.GeneratedAt);
        await Assert.That(result.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_PrereleaseNotesReadLater_UpdatesTheReport()
    {
        var entry = await SeedAsync();
        VersionDelta[] versions = [Version("2.0.0-rc.1"), Version("2.0.0", Release(Added))];
        _fixture.PrereleaseNotes.Unanswered.Add("2.0.0-rc.1");
        await WriteAsync(First(entry, versions));
        await Assert.That((await RowAsync(entry)).Content.Report.Severity).IsEqualTo(Severity.High);

        _fixture.PrereleaseNotes.Unanswered.Clear();
        _fixture.PrereleaseNotes.Notes["2.0.0-rc.1"] = Release(Removed);
        var result = await WriteAsync(Rescan(entry, versions));

        await Assert.That((await RowAsync(entry)).Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_PrereleaseNotesUnreadThisTime_KeepsTheBreaksTheyGave()
    {
        var entry = await SeedAsync();
        _fixture.PrereleaseNotes.Notes["2.0.0-rc.1"] = Release(Removed);
        await WriteAsync(First(entry, Version("1.1.0"), Version("2.0.0-rc.1"), Version("2.0.0", Release(Added))));

        _fixture.PrereleaseNotes.Notes.Clear();
        _fixture.PrereleaseNotes.Unanswered.Add("2.0.0-rc.1");
        var result = await WriteAsync(
            Rescan(entry, Version("1.1.0", Release(Added)), Version("2.0.0-rc.1"), Version("2.0.0", Release(Added))));

        await Assert.That((await RowAsync(entry)).Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_GuidesListedLater_AddsTheGuide()
    {
        var entry = await SeedAsync();
        await SaveGitHubSourceAsync(entry);
        await WriteAsync(First(entry, Version("2.0.0", Release(Added))) with { Online = false });
        var guide = new MigrationGuide(2, "https://github.com/test/repo/blob/main/docs/v2.md");
        await new MigrationGuideStore(_fixture.Connection).SaveAsync(
            GitHubRepo.Parse("https://github.com/test/repo")!, new KeptMigrationGuides(DateTime.UtcNow, new MigrationGuideListing([guide], [])), CancellationToken.None);

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Added))));

        await Assert.That((await RowAsync(entry)).Content.MigrationGuides).IsEquivalentTo([guide]);
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_GuideLookupFailsOnline_MarksTheReportForALaterScan()
    {
        var entry = await SeedAsync();
        await SaveGitHubSourceAsync(entry);
        _fixture.GuideLookupError = new HttpRequestException("no answer");

        await WriteAsync(First(entry, Version("2.0.0", Release(Added))));

        await Assert.That((await RowAsync(entry)).Content.HasUnreadNotes).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_CompareLinkFoundLater_AddsItWithoutCountingAnUpdate()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0", Release(Added))) with { Online = false });
        await Assert.That(_fixture.CompareLinks.Asked).IsEmpty().Because("an offline scan sends nothing");
        var offline = (await RowAsync(entry)).Content;
        await Assert.That(offline.HasUnreadCompareLink).IsTrue();
        await Assert.That(offline.HasUnreadNotes).IsTrue();

        _fixture.CompareLinks.Link = new CompareLink(CompareUrl, CouldNotLook: false);
        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Added))));

        await Assert.That((await RowAsync(entry)).Content.CompareUrl).IsEqualTo(CompareUrl);
        await Assert.That(_fixture.CompareLinks.Asked).IsEquivalentTo([(From, "2.0.0")]);
        await Assert.That(result.Updated).IsEqualTo(0).Because("the link is no news about the upgrade");
    }

    [Test]
    public async Task WriteReportsAsync_CompareLookupFailsOnARescan_KeepsTheLink()
    {
        var entry = await SeedAsync();
        _fixture.CompareLinks.Link = new CompareLink(CompareUrl, CouldNotLook: false);
        await WriteAsync(First(entry, Version("2.0.0")));

        _fixture.CompareLinks.Link = CompareLink.NotLookedUp;
        await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        var content = (await RowAsync(entry)).Content;
        await Assert.That(content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(content.CompareUrl).IsEqualTo(CompareUrl);
        await Assert.That(content.HasUnreadCompareLink).IsFalse().Because("the report has its link");
    }

    [Test]
    public async Task WriteReportsAsync_CompareLookupFailsOnline_MarksOnlyTheLinkForALaterScan()
    {
        var entry = await SeedAsync();
        _fixture.CompareLinks.Link = CompareLink.NotLookedUp;
        await WriteAsync(First(entry, Version("2.0.0", Release(Added))));

        var marked = (await RowAsync(entry)).Content;
        await Assert.That(marked.HasUnreadCompareLink).IsTrue();
        await Assert.That(marked.HasUnreadNotes).IsFalse();

        _fixture.CompareLinks.Link = new CompareLink(CompareUrl, CouldNotLook: false);
        await WriteAsync(Rescan(entry, Version("2.0.0", Release(Added))));

        var found = (await RowAsync(entry)).Content;
        await Assert.That(found.CompareUrl).IsEqualTo(CompareUrl);
        await Assert.That(found.HasUnreadCompareLink).IsFalse();
    }

    [Test]
    public async Task WriteReportsAsync_CompareLookupFailsWhileAFindingGoes_StillRemovesTheFinding()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")));
        var row = await RowAsync(entry);
        var guide = new MigrationGuide(2, "https://github.com/test/repo/blob/main/docs/v2.md");
        await _fixture.Reports.UpsertAsync(
            row with { Content = row.Content with { MigrationGuides = [guide] } }, [], CancellationToken.None);

        _fixture.CompareLinks.Link = CompareLink.NotLookedUp;
        await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        await Assert.That((await RowAsync(entry)).Content.MigrationGuides).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_EverythingReadAndNothingNew_ClearsTheMarkWithoutCountingIt()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Unanswered("1.1.0")));
        await Assert.That((await RowAsync(entry)).Content.HasUnreadNotes).IsTrue();

        var result = await WriteAsync(Rescan(entry, Version("1.1.0")));

        await Assert.That((await RowAsync(entry)).Content.HasUnreadNotes).IsFalse();
        await Assert.That(result.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_OfflineRescan_LeavesTheReport()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")));

        await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))) with { Online = false });

        await Assert.That((await RowAsync(entry)).Content.Report.Severity).IsEqualTo(Severity.High);
    }

    [Test]
    public async Task WriteReportsAsync_ReportFromBeforeKindsWereStored_IsLeftWhenItsVersionsHaveNotes()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0", Release(Added))));
        await ForgetKindsAsync(entry);

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        await Assert.That(result.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_FrozenPackage_UpdatesTheHeldBackReportAndKeepsItHeldBack()
    {
        var entry = await SeedAsync(isFrozen: true);
        await WriteAsync(First(entry, Version("2.0.0")));

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        var row = await RowAsync(entry);
        await Assert.That(row.IsSuppressed).IsTrue();
        await Assert.That(result.Updated).IsEqualTo(0).Because("the report list does not show it");
        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.Critical);
    }

    [Test]
    public async Task WriteReportsAsync_ReportStatesAnAdvisory_KeepsItAndItsGrade()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0")));
        var row = await RowAsync(entry);
        var advisory = new SecurityAdvisory("GHSA-kept", "CRITICAL", null, "kept", "", "");
        await _fixture.Reports.UpsertAsync(
            row with { Content = row.Content with { SecurityAdvisories = [advisory] } }, [], CancellationToken.None);

        await WriteAsync(
            Rescan(entry, Version("1.1.0", Release(Added))),
            FakeSecurityAdvisoryProvider.Throwing);

        var updated = await RowAsync(entry);
        await Assert.That(updated.Content.SecurityAdvisories).IsEquivalentTo([advisory]);
        await Assert.That(updated.Content.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(updated.Content.IntermediateVersions.Single().ChangelogExcerpts).IsEquivalentTo([Added]);
    }

    [Test]
    public async Task WriteReportsAsync_AnotherPrereleaseReadThisTime_KeepsTheBreakThatWentUnread()
    {
        var entry = await SeedAsync();
        _fixture.PrereleaseNotes.Notes["2.0.0-rc.1"] = Release(Removed);
        _fixture.PrereleaseNotes.Unanswered.Add("2.0.0-rc.2");
        await WriteAsync(First(entry, WithPrereleases(Version("1.1.0"))));

        _fixture.PrereleaseNotes.Notes.Clear();
        _fixture.PrereleaseNotes.Unanswered.Clear();
        _fixture.PrereleaseNotes.Notes["2.0.0-rc.2"] = Release(OtherRemoved);
        _fixture.PrereleaseNotes.Unanswered.Add("2.0.0-rc.1");
        var result = await WriteAsync(Rescan(entry, WithPrereleases(Version("1.1.0", Release(Added)))));

        await Assert.That(Breaks(await RowAsync(entry))).Contains("old parser");
        await Assert.That(result.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_GuideMissingWhileASourceIsUnread_KeepsTheGuide()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")));
        var row = await RowAsync(entry);
        var guide = new MigrationGuide(2, "https://github.com/test/repo/blob/main/docs/v2.md");
        await _fixture.Reports.UpsertAsync(
            row with { Content = row.Content with { MigrationGuides = [guide] } }, [], CancellationToken.None);

        var result = await WriteAsync(Rescan(entry, Unanswered("2.0.0", Release(Removed))));

        await Assert.That((await RowAsync(entry)).Content.MigrationGuides).IsEquivalentTo([guide]);
        await Assert.That(result.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_NotesGainedWhileAnotherSourceIsUnread_UpdatesTheReport()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")));

        var result = await WriteAsync(Rescan(entry, Unanswered("2.0.0", Release(Removed))));

        var row = await RowAsync(entry);
        await Assert.That(Breaks(row)).Contains("old parser");
        await Assert.That(row.Content.HasUnreadNotes).IsTrue().Because("a later scan still has something to read");
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_UnreadForSeveralScans_UpdatesOnceItCanBeRead()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Unanswered("2.0.0")));
        var before = await RowAsync(entry);

        await WriteAsync(Rescan(entry, Unanswered("2.0.0")));
        await WriteAsync(Rescan(entry, Unanswered("2.0.0")));
        await Assert.That((await RowAsync(entry)).GeneratedAt).IsEqualTo(before.GeneratedAt);

        var result = await WriteAsync(Rescan(entry, Version("2.0.0", Release(Removed))));

        await Assert.That(Breaks(await RowAsync(entry))).Contains("old parser");
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_NewPrereleaseWhileNotesAreUnread_KeepsTheReport()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0", Release(Removed))));

        await WriteAsync(NewVersions(entry, Unanswered("2.0.0"), Version("3.0.0-rc.1")));

        await Assert.That(Breaks(await RowAsync(entry))).Contains("old parser");
    }

    [Test]
    public async Task WriteReportsAsync_NewPrereleaseAndNotesReadLater_CountsTheUpdate()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0")));

        var result = await WriteAsync(NewVersions(entry, Version("2.0.0", Release(Removed)), Version("3.0.0-rc.1")));

        await Assert.That(Breaks(await RowAsync(entry))).Contains("old parser");
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WriteReportsAsync_NewReleaseOnAnOlderLine_IsListedInTheReport(bool online)
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0", Release(Removed))));

        var result = await WriteAsync(
            NewVersions(entry, Version("1.0.1"), Version("2.0.0", Release(Removed))) with { Online = online });

        await Assert.That((await RowAsync(entry)).Content.IntermediateVersions.Select(v => v.VersionString))
            .IsEquivalentTo(["1.0.1", "2.0.0"]);
        await Assert.That(result.Updated).IsEqualTo(0).Because("no notes or guides were newly read");
    }

    [Test]
    public async Task WriteReportsAsync_ReportFromBeforeKindsWereStored_GainsNotesForAVersionWithout()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0", Release(Added)), Version("2.0.0")));
        await ForgetKindsAsync(entry);

        var result = await WriteAsync(
            Rescan(entry, Version("1.1.0", Release(Added)), Version("2.0.0", Release(Removed))));

        await Assert.That(Breaks(await RowAsync(entry))).Contains("old parser");
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    private static VersionDelta[] WithPrereleases(VersionDelta older) =>
        [older, Version("2.0.0-rc.1"), Version("2.0.0-rc.2"), Version("2.0.0", Release(Added))];

    private static string Breaks(ChangeReportRecord row) => string.Join('|', row.Content.Report.Metadata.BreakingChanges);

    private static VersionEnrichment Release(string notes) =>
        new(ScanSourceType.GitHubReleases, notes, Kind: EnrichmentKind.PublishedRelease);

    private static VersionDelta Version(string version, params VersionEnrichment[] notes) =>
        new(version, new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc), notes, null);

    private static VersionDelta Unanswered(string version, params VersionEnrichment[] notes) =>
        Version(version, notes) with { HasUnansweredSource = true };

    private static ReportWriteContext First(InventoryEntry entry, params VersionDelta[] versions) =>
        ReportContexts.WithTransitions(entry.Id, From, versions, versions.ToDictionary(v => v.VersionString, _ => Guid.NewGuid()));

    /// <summary>A later scan that also recorded a new version, so it passes every version with its transition.</summary>
    private static ReportWriteContext NewVersions(InventoryEntry entry, params VersionDelta[] versions) =>
        First(entry, versions) with { Standing = AllOffered(versions) };

    private static Dictionary<string, RegistryStanding> AllOffered(VersionDelta[] versions) =>
        versions.ToDictionary(v => v.VersionString, _ => RegistryStanding.Offered);

    private static ReportWriteContext Rescan(InventoryEntry entry, params VersionDelta[] versions) =>
        ReportContexts.WithoutTransitions(entry.Id, From) with
        {
            RecordedDeltas = versions,
            Standing = AllOffered(versions),
        };

    private Task SaveGitHubSourceAsync(InventoryEntry entry) =>
        _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, "https://github.com/test/repo", "releases", string.Empty, IsVerified: true)],
            DateTime.UtcNow,
            CancellationToken.None);

    /// <summary>Makes the report look as an earlier ody wrote it, with no kinds on its versions.</summary>
    private async Task ForgetKindsAsync(InventoryEntry entry)
    {
        var row = await RowAsync(entry);
        await _fixture.Reports.UpsertAsync(
            row with
            {
                Content = row.Content with
                {
                    IntermediateVersions = [.. row.Content.IntermediateVersions.Select(v => v with { NotesKind = null })],
                },
            },
            [],
            CancellationToken.None);
    }

    private async Task<InventoryEntry> SeedAsync(bool isFrozen = false)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        return await _fixture.SeedAsync("npm", "test-package", From, "package.json", isFrozen);
    }

    private Task<ReportWriteResult> WriteAsync(ReportWriteContext context, ISecurityAdvisoryProvider? advisories = null) =>
        _fixture.CreateWriter(advisories ?? FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(context, CancellationToken.None);

    private async Task<ChangeReportRecord> RowAsync(InventoryEntry entry) =>
        (await _fixture.RowsAsync(entry.Id)).Single(r => !r.IsCurrentVersionReport);
}
