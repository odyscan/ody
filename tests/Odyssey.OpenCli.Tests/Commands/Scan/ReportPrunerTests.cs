using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ReportPrunerTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly SqliteLocalStore _store;
    private readonly ChangeReportStore _reports;
    private readonly ReportPruner _pruner;

    public ReportPrunerTests()
    {
        _temp = TempWorkspace.Create("odyssey-pruner");
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);
        _store = new SqliteLocalStore(connection);
        _reports = new ChangeReportStore(connection);
        _pruner = new ReportPruner(_reports, NullLogger<ReportPruner>.Instance);
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task PruneAdopted_FromNoLongerTheBaseline_RetiresTheRow()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("FluentValidation", "12.3.0");
        await SeedRowAsync(entry, "12.1.1", "12.3.0");

        var pruned = await _pruner.PruneAdoptedAsync([entry], [], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(1)
            .Because("discover advanced the baseline to 12.3.0, "
                + "so the 12.1.1→12.3.0 report describes an upgrade the repository has already taken");
        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task PruneAdopted_TransitiveReport_IsLeftToTheTransitivePass()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("FluentValidation", "12.3.0");
        await SeedRowAsync(entry, "12.1.1", "12.3.0");
        await _reports.UpsertAsync(
            ChangeReportRecord.OnCurrentVersion(
                integrationId: null, "nuget", "System.Text.Json", "8.0.0", new("vulnerable", Severity.High, ["packages.lock.json"], [])),
            [],
            CancellationToken.None);

        var pruned = await _pruner.PruneAdoptedAsync([entry], [], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(1);
        var left = (await _reports.ListAsync(CancellationToken.None)).Single();
        await Assert.That(left.Identifier).IsEqualTo("System.Text.Json")
            .Because("a transitive report has no integration and so no baseline");
    }

    [Test]
    public async Task PruneAdopted_DeleteFails_LogsAndKeepsGoing()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("FluentValidation", "12.3.0");
        await SeedRowAsync(entry, "12.1.1", "12.3.0");
        await RefuseDeletesAsync();

        var pruned = await _pruner.PruneAdoptedAsync([entry], [], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(0);
        await Assert.That(await _reports.ListAsync(CancellationToken.None)).Count().IsEqualTo(1);
    }

    /// <summary>Makes every delete on <c>change_reports</c> fail the way a locked or corrupt file would.</summary>
    private async Task RefuseDeletesAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={_temp.Workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER refuse_delete BEFORE DELETE ON change_reports
            BEGIN SELECT RAISE(ABORT, 'refused'); END;
            """;
        await command.ExecuteNonQueryAsync();
    }

    [Test]
    public async Task PruneAdopted_OpenUpgrade_KeepsTheRow()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("FluentValidation", "12.1.1");
        await SeedRowAsync(entry, "12.1.1", "12.3.0");

        var pruned = await _pruner.PruneAdoptedAsync([entry], [], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(0);
        await Assert.That(await _reports.ListAsync(CancellationToken.None)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task PruneAdopted_FailedScan_KeepsThatIntegrationsRows()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("Sample", "2.0.0");
        await SeedRowAsync(entry, "1.0.0", "3.0.0");

        var pruned = await _pruner.PruneAdoptedAsync([entry], [entry], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(0);
        await Assert.That(await _reports.ListAsync(CancellationToken.None)).Count().IsEqualTo(1)
            .Because("the scan failed before it could write the replacement 2.0.0→3.0.0 report, "
                + "and hiding the pending upgrade would be worse than a stale one");
    }

    [Test]
    public async Task PruneAdopted_UnresolvedBaseline_KeepsTheRow()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("Sample", version: null);
        await SeedRowAsync(entry, "1.0.0", "3.0.0");

        var pruned = await _pruner.PruneAdoptedAsync([entry], [], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(0);
    }

    [Test]
    public async Task PruneAdopted_IntegrationOutsideTheInventory_KeepsTheRow()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedAsync("Sample", "2.0.0");
        await SeedRowAsync(entry, "1.0.0", "3.0.0");

        var pruned = await _pruner.PruneAdoptedAsync([], [], CancellationToken.None);

        await Assert.That(pruned).IsEqualTo(0)
            .Because("nothing is known about the row's integration this run, so nothing can be concluded");
    }

    private async Task<InventoryEntry> SeedAsync(string identifier, string? version)
    {
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        return await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = "nuget",
            Identifier = identifier,
            ResolvedVersion = version,
            ResolvedFeedUrl = "https://api.nuget.org/v3/index.json",
            DiscoveredAt = now,
            UpdatedAt = now,
        }, CancellationToken.None);
    }

    private Task SeedRowAsync(InventoryEntry entry, string from, string to) =>
        _reports.UpsertAsync(new ChangeReportRecord
        {
            IntegrationId = entry.Id,
            Ecosystem = entry.Ecosystem,
            Identifier = entry.Identifier,
            FromVersion = from,
            ToVersion = to,
            GeneratedAt = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
            Content = new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("stale", Severity.Low, new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                []),
        }, [], CancellationToken.None);
}
