using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Digest;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>A major whose stable notes list no break takes its breaks from the notes of its prereleases.</summary>
public sealed class LocalReportWriterPrereleaseNotesTests : IDisposable
{
    private const string Removed = "### Removed\n- The old parser";

    private static readonly ConfiguredSource Source =
        new(ScanSourceType.GitHubReleases, "https://github.com/test/repo") { Credential = AuthCredential.None };

    private readonly LocalReportWriterFixture _fixture = new();

    private FakePrereleaseNotesReader Reader => _fixture.PrereleaseNotes;

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_BreakOnlyInAPrerelease_IsListedUnderTheStableVersion()
    {
        Reader.Notes["2.0.0-rc.3"] = Release(Removed);

        var row = await MajorUpdateAsync();

        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(row.Digest().BreakingChanges)
            .IsEquivalentTo([new DigestEntry("2.0.0", "The old parser (from 2.0.0-rc.3)")]);
        await Assert.That(row.Content.IntermediateVersions.Select(v => v.VersionString)).IsEquivalentTo(["2.0.0"])
            .Because("a prerelease stays out of the version list");
        await Assert.That(Reader.Sources).IsEquivalentTo([Source]);
    }

    [Test]
    public async Task WriteReportsAsync_VersionsRecordedByAnEarlierScan_StillReadTheirPrereleases()
    {
        Reader.Notes["2.0.0-rc.3"] = Release(Removed);

        var row = await MajorUpdateAsync(rescan: true);

        await Assert.That(row.Digest().BreakingChanges)
            .IsEquivalentTo([new DigestEntry("2.0.0", "The old parser (from 2.0.0-rc.3)")]);
    }

    [Test]
    public async Task WriteReportsAsync_StableNotesListTheBreak_ReadsNoPrerelease()
    {
        var row = await MajorUpdateAsync(stableNotes: Removed);

        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(Reader.Asked).IsEmpty();
    }

    [Test]
    [Arguments(false, false, Severity.Medium, "a prerelease without notes is not a failure")]
    [Arguments(true, false, Severity.High, "nobody could read the notes that may list a break")]
    [Arguments(true, true, Severity.Medium, "another source gave the prerelease its notes")]
    public async Task WriteReportsAsync_NoBreakInAnyPrerelease_IsGradedByWhetherTheyWereRead(
        bool unanswered, bool hasNotes, Severity expected, string because)
    {
        if (unanswered)
        {
            Reader.Unanswered.Add("2.0.0-rc.3");
        }

        if (hasNotes)
        {
            Reader.Notes["2.0.0-rc.3"] = Release("- Added a CLI");
        }

        var row = await MajorUpdateAsync();

        await Assert.That(row.Content.Report.Severity).IsEqualTo(expected).Because(because);
    }

    [Test]
    public async Task WriteReportsAsync_PrereleaseWithOnlyRegistryNotes_AddsNoBreak()
    {
        Reader.Notes["2.0.0-rc.3"] = Release(Removed) with { Kind = EnrichmentKind.RegistryMetadata };

        var row = await MajorUpdateAsync();

        await Assert.That(row.Content.Report.Metadata.BreakingChanges).IsEmpty()
            .Because("registry notes can hold the package's whole history");
    }

    [Test]
    public async Task WriteReportsAsync_Offline_ReadsNoPrereleaseAndStaysHigh()
    {
        var row = await MajorUpdateAsync(online: false);

        await Assert.That(Reader.Asked).IsEmpty();
        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.High);
    }

    [Test]
    public async Task WriteReportsAsync_WorkspaceRunsAPrerelease_ReadsNoneAgain()
    {
        await MajorUpdateAsync(from: "1.9.0-beta.1");

        await Assert.That(Reader.Asked).IsEmpty()
            .Because("the report already shows prereleases with their own notes");
    }

    private static VersionEnrichment Release(string notes) =>
        new(ScanSourceType.GitHubReleases, notes, Kind: EnrichmentKind.PublishedRelease);

    /// <summary>The row of an update to 2.0.0, whose scan also found 2.0.0-rc.3 and looked up no notes for it.</summary>
    private async Task<ChangeReportRecord> MajorUpdateAsync(
        string stableNotes = "- Added a browser build", string from = "1.0.42", bool online = true, bool rescan = false)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "ua-parser-js", from, "package.json");
        List<VersionDelta> found =
        [
            new("2.0.0-rc.3", DateTime.UtcNow, [], null),
            new("2.0.0", DateTime.UtcNow, [Release(stableNotes)], null),
        ];
        var context = rescan
            ? ReportWriteContext.WithoutTransitions(entry.Id, from) with
            {
                RecordedDeltas = found,
                Standing = new Dictionary<string, RegistryStanding> { ["2.0.0"] = RegistryStanding.Offered },
            }
            : new ReportWriteContext(entry.Id, from, found, found.ToDictionary(d => d.VersionString, _ => Guid.NewGuid()));

        await _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(
            context with { CheckAdvisories = online, Sources = [Source] }, CancellationToken.None);

        return (await _fixture.RowsAsync(entry.Id)).Single();
    }
}
