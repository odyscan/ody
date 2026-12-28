using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>An update report says what the newer version removed from the package's public API.</summary>
public sealed class LocalReportWriterPublicApiTests : IDisposable
{
    private const string From = "1.0.0";

    private static readonly PublicApiComparison Removal = new(
        [new RemovedApi("Test.Gone", [], "lib/net8.0/Test.dll"), new RemovedApi("Test.Kept", ["Run"], "lib/net8.0/Test.dll")],
        ["Test.Old is now obsolete. Use New."]);

    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_MajorRemovesPublicNames_IsCriticalAndListsThem()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = Removal;

        await WriteAsync(First(entry, "2.0.0"));

        var row = await RowAsync(entry);
        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(row.ToMarkdown()).Contains(
            """
            ## Removed from the public API
            - `Test.Gone`, the whole type (lib/net8.0/Test.dll)
            - `Test.Kept`: `Run` (lib/net8.0/Test.dll)
            """);
        await Assert.That(row.ToDigestMarkdown(showFull: null)).Contains("- `Test.Kept`: `Run`");
        await Assert.That(row.Content.Report.Summary).EndsWith("API removed from 2 type(s)");
        await Assert.That(row.Content.Report.Metadata.Deprecations).IsEquivalentTo(["Test.Old is now obsolete. Use New."]);
    }

    [Test]
    public async Task WriteReportsAsync_ImportPathsLoseNames_SaysSoInTheReportAndTheJson()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = new PublicApiComparison(
            [
                new RemovedApi("test/gone", [], "gone.d.ts") { IsImportPath = true },
                new RemovedApi("test", ["useGone"], "index.d.ts") { IsImportPath = true },
                new RemovedApi("Options", ["lost"], "index.d.ts"),
            ],
            []);

        await WriteAsync(First(entry, "2.0.0"));

        var row = await RowAsync(entry);
        await Assert.That(row.ToMarkdown()).Contains(
            """
            - `test/gone`, the whole import path (gone.d.ts)
            - `test`: `useGone` (index.d.ts)
            - `Options`: `lost` (index.d.ts)
            """);
        await Assert.That(row.Content.Report.Summary).EndsWith("API removed from 2 import path(s) and 1 type(s)");
        var json = ReportEnvelopeJsonWriter.Build("report show", "/repo", [row], ReportBody.Digest, includeSummary: false);
        await Assert.That(json["reports"]![0]!["removedApis"]!.AsArray().Select(removed => (bool)removed!["isImportPath"]!))
            .IsEquivalentTo([true, true, false]);
    }

    [Test]
    [Arguments("nuget", "1.1.0")]
    [Arguments("npm", "2.0.0")]
    public async Task WriteReportsAsync_SmallerUpgradeOrOtherEcosystem_DownloadsNothing(string ecosystem, string to)
    {
        var entry = await SeedAsync(ecosystem);

        await WriteAsync(First(entry, to));

        await Assert.That(_fixture.PublicApis.Asked).IsEmpty();
        await Assert.That((await RowAsync(entry)).Content.HasReadPublicApi).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_SameUpgradeAgain_IsNotDownloadedTwice()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = Removal;
        await WriteAsync(First(entry, "2.0.0"));
        await ForgetComparisonAsync(entry);

        var result = await WriteAsync(Rescan(entry, "2.0.0"));

        await Assert.That(_fixture.PublicApis.Asked).IsEquivalentTo([(From, "2.0.0")]);
        await Assert.That((await RowAsync(entry)).Content.Report.Metadata.RemovedApis.Length).IsEqualTo(2);
        await Assert.That(result.Updated).IsEqualTo(1).Because("a report from before the comparison gains its findings");
    }

    [Test]
    public async Task WriteReportsAsync_DownloadFails_SaysSoAndTheNextScanTriesAgain()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = null;
        await WriteAsync(First(entry, "2.0.0"));
        await Assert.That((await RowAsync(entry)).ToMarkdown())
            .Contains("Public API not compared: the package files could not be downloaded; the next scan tries again.");

        _fixture.PublicApis.Found = Removal;
        var result = await WriteAsync(Rescan(entry, "2.0.0"));

        var row = await RowAsync(entry);
        await Assert.That(row.Content.PublicApiNotCompared).IsEmpty();
        await Assert.That(row.Content.Report.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_CannotBeCompared_SaysWhyAndDoesNotTryAgain()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = PublicApiComparison.Impossible("a package file is over 50 MB");
        await WriteAsync(First(entry, "2.0.0"));

        await WriteAsync(Rescan(entry, "2.0.0"));

        await Assert.That((await RowAsync(entry)).ToMarkdown()).Contains("Public API not compared: a package file is over 50 MB.");
        await Assert.That(_fixture.PublicApis.Asked).HasSingleItem();
    }

    [Test]
    public async Task WriteReportsAsync_Offline_DownloadsNothing()
    {
        var entry = await SeedAsync();

        await WriteAsync(First(entry, "2.0.0") with { Online = false });

        await Assert.That(_fixture.PublicApis.Asked).IsEmpty();
        var row = await RowAsync(entry);
        await Assert.That(row.Content.HasReadPublicApi).IsFalse();
        await Assert.That(row.Content.PublicApiNotCompared).IsEqualTo("the scan was offline; the next online scan compares it");
    }

    [Test]
    public async Task WriteReportsAsync_LaterScanFindsOnlyObsoleteNames_CountsAsAnUpdate()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = null;
        await WriteAsync(First(entry, "2.0.0"));

        _fixture.PublicApis.Found = Removal with { Removed = [] };
        var result = await WriteAsync(Rescan(entry, "2.0.0"));

        await Assert.That(result.Updated).IsEqualTo(1);
    }

    [Test]
    public async Task Improves_ComparisonMissingThisTime_KeepsTheReport()
    {
        var entry = await SeedAsync();
        _fixture.PublicApis.Found = Removal;
        await WriteAsync(First(entry, "2.0.0"));
        var open = (await RowAsync(entry)).Content with { HasUnreadNotes = true };
        var metadata = open.Report.Metadata with { RemovedApis = [] };

        var refresh = new ReportRefresh(
            open, open with { HasUnreadNotes = false, HasReadPublicApi = false, Report = open.Report with { Metadata = metadata } });

        await Assert.That(refresh.Improves).IsFalse();
    }

    [Test]
    public async Task ToMarkdown_ManyRemovals_CountsTheRest()
    {
        var entry = await SeedAsync();
        string[] members = [.. Enumerable.Range(0, MarkdownRemovedApiExtensions.MaxMembers + 2).Select(i => $"M{i}")];
        _fixture.PublicApis.Found = new PublicApiComparison(
            [.. Enumerable.Range(0, MarkdownRemovedApiExtensions.MaxTypes + 3).Select(i => new RemovedApi($"Test.T{i}", members, "lib/net8.0/Test.dll"))],
            []);

        await WriteAsync(First(entry, "2.0.0"));

        var markdown = (await RowAsync(entry)).ToMarkdown();
        await Assert.That(markdown).Contains("`M9` and 2 more (lib/net8.0/Test.dll)").And.Contains("- and 3 more types, all in --json");
        await Assert.That(markdown).DoesNotContain("Test.T20");

        var json = ReportEnvelopeJsonWriter.Build("report show", "/repo", [await RowAsync(entry)], ReportBody.Digest, includeSummary: false);
        var removed = json["reports"]![0]!["removedApis"]!.AsArray();
        await Assert.That(removed.Count).IsEqualTo(MarkdownRemovedApiExtensions.MaxTypes + 3);
        await Assert.That(removed[0]!["members"]!.AsArray().Count).IsEqualTo(members.Length);
    }

    private static ReportWriteContext First(InventoryEntry entry, string to) =>
        NewVersions(entry.Id, From, to) with { Sources = Registry(entry) };

    private static ReportWriteContext Rescan(InventoryEntry entry, string to) =>
        ReportContexts.WithoutTransitions(entry.Id, From) with
        {
            RecordedDeltas = NewVersions(entry.Id, From, to).VersionDeltas,
            Standing = Standing(to, RegistryStanding.Offered),
            Sources = Registry(entry),
        };

    private static ConfiguredSource[] Registry(InventoryEntry entry) =>
        [new(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", entry.Identifier, Ecosystem: entry.Ecosystem) { Credential = AuthCredential.None }];

    /// <summary>Makes the report look as an ody from before the comparison wrote it.</summary>
    private async Task ForgetComparisonAsync(InventoryEntry entry)
    {
        var row = await RowAsync(entry);
        var report = row.Content.Report;
        await _fixture.Reports.UpsertAsync(
            row with
            {
                Content = row.Content with
                {
                    HasReadPublicApi = false,
                    Report = report with { Severity = Severity.High, Metadata = report.Metadata with { RemovedApis = [] } },
                },
            },
            [],
            CancellationToken.None);
    }

    private async Task<InventoryEntry> SeedAsync(string ecosystem = "nuget")
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        return await _fixture.SeedAsync(ecosystem, "Test.Package", From, "app.csproj");
    }

    private Task<ReportWriteResult> WriteAsync(ReportWriteContext context) =>
        _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(context, CancellationToken.None);

    private async Task<ChangeReportRecord> RowAsync(InventoryEntry entry) =>
        (await _fixture.RowsAsync(entry.Id)).Single(r => !r.IsCurrentVersionReport);
}
