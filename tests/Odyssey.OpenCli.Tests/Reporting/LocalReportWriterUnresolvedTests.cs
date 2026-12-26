using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Commands.Handoff;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>A report lists the notes and guides ody did not find, with the links where they may be.</summary>
public sealed class LocalReportWriterUnresolvedTests : IDisposable
{
    private const string From = "1.0.0";
    private const string NotesPage = "https://example.test/changelog.html";
    private const string Homepage = "https://example.test/";
    private const string Changelog = "https://github.com/test/repo/blob/HEAD/CHANGELOG.md";
    private const string Releases = "https://github.com/test/repo/releases";

    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task Show_NotesAndGuidesMissing_ListsThemWithTheLinksInOrder()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("2.0.0"), Version("2.1.0", "- Added a thing"), Version("3.0.0")));
        await SaveSourcesAsync(entry);

        var row = await RowAsync(entry);
        const string section =
            """
            ## Not found
            - Release notes: none found for 2 of 3 versions
            - Migration guide: none found for major 2, 3
            - Look in: `https://example.test/changelog.html`
            - Look in: `https://github.com/test/repo/blob/HEAD/CHANGELOG.md`
            - Look in: `https://github.com/test/repo/releases`
            - Look in: `https://example.test/`
            """;
        await Assert.That(row.ToMarkdown()).Contains(section);
        await Assert.That(row.ToDigestMarkdown(showFull: null)).Contains(section);
        var unresolved = Json(row);
        await Assert.That(Strings(unresolved, "versionsWithoutNotes")).IsEquivalentTo(["2.0.0", "3.0.0"]);
        await Assert.That(unresolved["majorsWithoutGuide"]!.AsArray().Select(m => (int)m!)).IsEquivalentTo([2, 3]);
        await Assert.That(string.Join(' ', Strings(unresolved, "candidateUrls")))
            .IsEqualTo(string.Join(' ', NotesPage, Changelog, Releases, Homepage));
    }

    [Test]
    public async Task Handoff_NotesMissing_SaysHowManyAndCountsThemInTheJson()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0"), Version("1.2.0")));

        var (text, json) = Handoff(await RowAsync(entry));

        await Assert.That(text).Contains("\nno notes for 2 of 2 versions\n");
        await Assert.That((int)json["unresolved"]!["versionsWithoutNotes"]!).IsEqualTo(2);
        await Assert.That(Strings(json["unresolved"]!, "candidateUrls")).IsEquivalentTo([NotesPage, Homepage]);
    }

    [Test]
    [Arguments("- Added a thing", "no known breaking change, no notes for 1 of 2 versions")]
    [Arguments("### Removed\n- The old parser", "1 breaking change (1.2.0), no notes for 1 of 2 versions")]
    public async Task Handoff_SomeNotesMissing_AddsThemToTheReason(string notes, string expected)
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0"), Version("1.2.0", notes)));

        await Assert.That(Handoff(await RowAsync(entry)).Text).Contains($"\n{expected}\n");
    }

    [Test]
    public async Task Handoff_OnlyVersionHasNoNotes_SaysNoReleaseNotes()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0")));

        await Assert.That(Handoff(await RowAsync(entry)).Text).Contains("\nno release notes\n");
    }

    [Test]
    public async Task Show_NothingMissing_HasNoSectionAndNullInTheJson()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0", "- Added a thing")));

        var row = await RowAsync(entry);

        await Assert.That(row.ToMarkdown()).DoesNotContain("Not found");
        await Assert.That(Handoff(row).Json["unresolved"]).IsNull();
        var json = Envelope(row);
        await Assert.That(json.ContainsKey("unresolved")).IsTrue();
        await Assert.That(json["unresolved"]).IsNull();
    }

    [Test]
    public async Task MajorsWithoutGuide_GuideNamesNoMajor_CountsForAll()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("3.0.0", "- Added a thing")));
        var row = await RowAsync(entry);

        var guided = row with { Content = row.Content with { MigrationGuides = [new MigrationGuide(null, "https://example.test/MIGRATION.md")] } };

        await Assert.That(UnresolvedUpgrade.Of(row)!.MajorsWithoutGuide).IsEquivalentTo([2, 3]);
        await Assert.That(UnresolvedUpgrade.Of(guided)).IsNull();
    }

    [Test]
    public async Task Show_EachVersionNamesItsOwnPage_KeepsTheNewestThree()
    {
        var entry = await SeedAsync();
        VersionDelta[] versions =
        [
            .. Enumerable.Range(1, 5).Select(i => Version($"1.{i}.0") with { UnreadNotesPage = $"https://example.test/1.{i}.0", Homepage = "" }),
        ];

        await WriteAsync(First(entry, versions));

        await Assert.That(string.Join(' ', Strings(Json(await RowAsync(entry)), "candidateUrls")))
            .IsEqualTo("https://example.test/1.5.0 https://example.test/1.4.0 https://example.test/1.3.0");
    }

    [Test]
    public async Task Show_ManyMajorsAndLinks_CountsTheRest()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("13.0.0")));
        var row = await RowAsync(entry) with { SourceUrls = [.. Enumerable.Range(1, 4).Select(i => $"https://github.com/test/repo{i}/releases")] };

        await Assert.That(row.ToMarkdown()).Contains(
            """
            - Release notes: none found
            - Migration guide: none found for major 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 and 2 more
            - Look in: `https://example.test/changelog.html`
            - Look in: `https://github.com/test/repo1/releases`
            - Look in: `https://github.com/test/repo2/releases`
            - Look in: `https://github.com/test/repo3/releases`
            - Look in: `https://github.com/test/repo4/releases`
            - and 1 more link, all in --json
            """);
    }

    [Test]
    public async Task CandidateUrls_LocalLinks_AreLeftOutWhereverTheyComeFrom()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0") with { UnreadNotesPage = "http://localhost/notes", Homepage = "http://10.0.0.1/" }));

        var row = await RowAsync(entry) with { SourceUrls = ["http://app.localhost/CHANGELOG.md"] };

        await Assert.That(row.Content.Homepage).IsEmpty();
        await Assert.That(Strings(Json(row), "candidateUrls")).IsEmpty();
    }

    [Test]
    public async Task CandidateUrls_VersionWithNotes_DoesNotAddItsPage()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0"), Version("1.2.0", "- Added a thing") with { UnreadNotesPage = "https://example.test/1.2.0" }));

        await Assert.That(Strings(Json(await RowAsync(entry)), "candidateUrls")).IsEquivalentTo([NotesPage, Homepage]);
    }

    [Test]
    [Arguments(Releases + "/", 2)]
    [Arguments("https://example.test/CHANGELOG.html", 3)]
    public async Task CandidateUrls_LinksThatLookAlike_MergesOnlyThoseToOnePage(string homepage, int links)
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0") with { Homepage = homepage }));

        var row = await RowAsync(entry) with { SourceUrls = [Releases] };

        await Assert.That(Strings(Json(row), "candidateUrls").Count()).IsEqualTo(links);
    }

    [Test]
    public async Task WriteReportsAsync_RegistryFailedBriefly_AddsThePageAtTheNextScan()
    {
        var entry = await SeedAsync();
        await WriteAsync(First(entry, Version("1.1.0") with { UnreadNotesPage = "", HasReadGap = true }));

        await WriteAsync(ReportWriteContext.WithoutTransitions(entry.Id, From) with
        {
            RecordedDeltas = [Version("1.1.0")],
            Standing = new Dictionary<string, RegistryStanding> { ["1.1.0"] = RegistryStanding.Offered },
        });

        await Assert.That(Strings(Json(await RowAsync(entry)), "candidateUrls")).Contains(NotesPage);
    }

    [Test]
    [Arguments("https://example.test/notes", true)]
    [Arguments("http://example.test/notes", true)]
    [Arguments("http://169.254.169.254/latest/meta-data", false)]
    [Arguments("http://[::1]/", false)]
    [Arguments("http://localhost:8080/", false)]
    [Arguments("http://127.0.0.1./", false)]
    [Arguments("http://localhost./", false)]
    [Arguments("http://app.localhost/", false)]
    [Arguments("http://metadata.google.internal/", false)]
    [Arguments("http://printer.LOCAL/", false)]
    [Arguments("http://router.lan/", false)]
    [Arguments("http://nas.home.arpa/", false)]
    [Arguments("https://internal.example.test/", true)]
    [Arguments("https://user:secret@example.test/", false)]
    [Arguments("javascript:alert(1)", false)]
    [Arguments("see the site", false)]
    [Arguments("", false)]
    public async Task Openable_KeepsOnlyWebLinksToANamedHost(string url, bool kept) =>
        await Assert.That(UnresolvedUpgrade.Openable(url)).IsEqualTo(kept ? url : string.Empty);

    [Test]
    public async Task WriteReportsAsync_ReportFromBeforeTheLinks_GainsThemWithoutCountingAnUpdate()
    {
        var entry = await SeedAsync();
        await SaveSourcesAsync(entry);
        await WriteAsync(First(entry, Version("1.1.0")));
        var row = await RowAsync(entry);
        await _fixture.Reports.UpsertAsync(
            row with { Content = row.Content with { UnreadNotesPages = null, Homepage = "" } }, [], CancellationToken.None);
        await Assert.That(Strings(Json(await RowAsync(entry)), "candidateUrls")).IsEquivalentTo([Changelog, Releases]);

        var result = await WriteAsync(ReportWriteContext.WithoutTransitions(entry.Id, From) with
        {
            RecordedDeltas = [Version("1.1.0")],
            Standing = new Dictionary<string, RegistryStanding> { ["1.1.0"] = RegistryStanding.Offered },
        });

        await Assert.That(Strings(Json(await RowAsync(entry)), "candidateUrls")).IsEquivalentTo([NotesPage, Changelog, Releases, Homepage]);
        await Assert.That(result.Updated).IsEqualTo(0);
    }

    private static JsonObject Envelope(ChangeReportRecord row) =>
        ReportEnvelopeJsonWriter.Build("report show", "/repo", [row], ReportBody.Digest, includeSummary: false)["reports"]![0]!.AsObject();

    private static JsonObject Json(ChangeReportRecord row) => Envelope(row)["unresolved"]!.AsObject();

    private static IEnumerable<string> Strings(JsonNode node, string field) => node[field]!.AsArray().Select(value => (string)value!);

    private static (string Text, JsonNode Json) Handoff(ChangeReportRecord row)
    {
        var document = HandoffDocument.Build([row], DiscoveryFilter.None, includeSuppressed: false, DateTime.UnixEpoch, command => $"ody {command}");
        return (document.Text, HandoffJson.Build("/repo", [row], document)["reports"]![0]!);
    }

    private static VersionDelta Version(string version, string notes = "") =>
        new(version, new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc),
            notes.Length == 0 ? [] : [new VersionEnrichment(ScanSourceType.GitHubReleases, notes, Kind: EnrichmentKind.PublishedRelease)], null)
        {
            UnreadNotesPage = notes.Length == 0 ? NotesPage : string.Empty,
            Homepage = Homepage,
        };

    private static ReportWriteContext First(InventoryEntry entry, params VersionDelta[] versions) =>
        new(entry.Id, From, versions, versions.ToDictionary(v => v.VersionString, _ => Guid.NewGuid()));

    private Task SaveSourcesAsync(InventoryEntry entry) =>
        _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [
                Source(ScanSourceType.GitHubReleases, "https://api.github.com/repos/test/repo/releases"),
                Source(ScanSourceType.Changelog, "https://raw.githubusercontent.com/test/repo/HEAD/CHANGELOG.md"),
                Source(ScanSourceType.Rss, "https://example.test/feed.xml"),
            ],
            DateTime.UnixEpoch,
            CancellationToken.None);

    private static DiscoveredEnrichmentSource Source(ScanSourceType type, string url) => new(type, url, "", "", IsVerified: true);

    private async Task<InventoryEntry> SeedAsync()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        return await _fixture.SeedAsync("nuget", "Test.Package", From, "app.csproj");
    }

    private Task<ReportWriteResult> WriteAsync(ReportWriteContext context) =>
        _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(context, CancellationToken.None);

    private async Task<ChangeReportRecord> RowAsync(InventoryEntry entry) =>
        (await _fixture.RowsAsync(entry.Id)).Single(r => !r.IsCurrentVersionReport);
}
