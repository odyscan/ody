using System.Text.Json;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Scan.ScanCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandHandlerPruneTests : IDisposable
{
    private readonly ScanCommandHandlerFixture _fixture = new();
    private readonly SqliteLocalStore _localStore;
    private readonly FakeIntegrationScanner _scanner;

    public ScanCommandHandlerPruneTests()
    {
        _localStore = _fixture.LocalStore;
        _scanner = _fixture.Scanner;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task Run_ReportForAdoptedUpgrade_IsPrunedOnScan()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "FluentValidation", "12.3.0");
        await SeedReportAsync(entry, "12.1.1", "12.3.0");

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(await ReportsAsync()).IsEmpty()
            .Because("discover moved the baseline to 12.3.0, so the stored 12.1.1→12.3.0 report is adopted");
    }

    [Test]
    public async Task Run_OpenUpgradeReport_SurvivesScan()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "FluentValidation", "12.1.1");
        _scanner.WithVersions(entry.Id, NewDelta("12.3.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)));

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        var report = (await ReportsAsync()).Single();
        await Assert.That((report.FromVersion, report.ToVersion)).IsEqualTo(("12.1.1", "12.3.0"));
    }

    [Test]
    public async Task Run_FailedScan_DoesNotPruneThatIntegrationsReports()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var failing = await SeedAsync("nuget", "Sample", "2.0.0");
        _scanner.FailWith(failing.Id, new InvalidOperationException("registry blew up"));
        await SeedReportAsync(failing, "1.0.0", "3.0.0");

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError);
        await Assert.That(await ReportsAsync()).Count().IsEqualTo(1)
            .Because("the scan fails before writing the 2.0.0→3.0.0 report, "
                + "so dropping 1.0.0→3.0.0 would hide a pending upgrade");
    }

    [Test]
    public async Task Run_SharedPackageWithFailedManifest_KeepsTheFailedManifestsReport()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "FluentValidation", "12.1.1");
        var failing = await SeedAsync("nuget", "FluentValidation", "12.3.0");
        _scanner.FailWith(failing.Id, new InvalidOperationException("registry blew up"));
        await SeedReportAsync(failing, "12.3.0", "12.4.0");

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError);
        await Assert.That(await ReportsAsync()).Count().IsEqualTo(1)
            .Because("the manifest that scanned at 12.1.1 must not make the failed one's open report look adopted");
    }

    [Test]
    public async Task Run_JsonOutput_IncludesPrunedCount()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("nuget", "FluentValidation", "12.3.0");
        await SeedReportAsync(entry, "12.1.1", "12.3.0");

        var (exit, stdout, _) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var summary = document.RootElement.GetProperty("summary");
        await Assert.That(summary.GetProperty("pruned").GetInt32()).IsEqualTo(1);
    }

    [Test]
    public async Task Run_ScopedScan_StillPrunesOutOfScopeAdoptedReport()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("npm", "left-pad", "1.0.0");
        var adopted = await SeedAsync("nuget", "FluentValidation", "12.3.0");
        await SeedReportAsync(adopted, "12.1.1", "12.3.0");

        var (exit, _, _) = await InvokeAsync(
            OutputFormat.Text, filter: new DiscoveryFilter(["npm"], null));

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_scanner.Calls).Count().IsEqualTo(1);
        await Assert.That(_scanner.Calls[0].Sources[0].PackageId).IsEqualTo("left-pad");
        await Assert.That(await ReportsAsync()).IsEmpty().Because("scope limits scanning, not pruning");
    }

    [Test]
    public async Task Run_AdoptedReportForUntrackedIntegration_IsStillPruned()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        var untracked = await SeedAsync("nuget", "FluentValidation", "12.3.0", tracked: false);
        await SeedReportAsync(untracked, "12.1.1", "12.3.0");

        var (exit, _, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(_scanner.Calls).Count().IsEqualTo(0);
        await Assert.That(await ReportsAsync()).IsEmpty().Because("tracking limits scanning, not pruning");
    }

    /// <summary>A row an earlier scan left behind.</summary>
    private Task SeedReportAsync(InventoryEntry entry, string from, string to) =>
        _fixture.ChangeReports.UpsertAsync(new ChangeReportRecord
        {
            IntegrationId = entry.Id,
            Ecosystem = entry.Ecosystem,
            Identifier = entry.Identifier,
            FromVersion = from,
            ToVersion = to,
            GeneratedAt = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new Odyssey.Reporting.Models.ChangeReportResult(
                    "stale", Odyssey.Reporting.Models.Severity.Low, new Odyssey.Reporting.Models.ChangeReportMetadata([], [], [], [])),
                [],
                [],
                []),
        }, [], CancellationToken.None);

    private Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(
        OutputFormat format, bool noEnrichment = false, DiscoveryFilter? filter = null) =>
        _fixture.InvokeAsync(format, noEnrichment, filter);

    private Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, bool tracked = true,
        string feedUrl = "https://feed.test/v3/index.json") =>
        _fixture.SeedAsync(ecosystem, name, version, tracked, feedUrl);

    private Task<IReadOnlyList<ChangeReportRecord>> ReportsAsync() => _fixture.ReportsAsync();
}
