using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Advisories;
using TUnit.Assertions.Enums;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class ChangeReportStoreTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly SqliteLocalStore _store;
    private readonly ChangeReportStore _reports;

    public ChangeReportStoreTests()
    {
        _temp = TempWorkspace.Create("odyssey-change-reports");
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);
        _store = new SqliteLocalStore(connection);
        _reports = new ChangeReportStore(connection);
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Upsert_ThenList_RoundTripsEveryColumnAndTheContent()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        var advisory = new SecurityAdvisory("CVE-2026-1", "HIGH", 8.8, "RCE.", "8.4.1", "https://osv.dev/CVE-2026-1");
        var record = Record(entry, "8.4.0", "8.6.0") with
        {
            IsSuppressed = true,
            FreezeNote = "held",
            Content = new ChangeReportContent(
                new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult("Two releases.", Severity.High, new ChangeReportMetadata(["Removed X"], ["Old Y"], ["New Z"], ["Do W"])),
                [new ChangeReportContent.IntermediateVersion("8.5.0", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), ["notes"])],
                ["src/App.csproj", "src/Other.csproj"],
                [advisory]),
        };

        await _reports.UpsertAsync(record, [], CancellationToken.None);

        var read = (await _reports.ListAsync(entry.Id, CancellationToken.None)).Single();
        await Assert.That(read with { Content = record.Content }).IsEqualTo(record);
        await Assert.That(read.Content.ReleasedAt).IsEqualTo(record.Content.ReleasedAt);
        await Assert.That(read.Content.Report.Summary).IsEqualTo("Two releases.");
        await Assert.That(read.Content.Report.Severity).IsEqualTo(Severity.High);
        await Assert.That(read.Content.Report.Metadata.BreakingChanges).IsEquivalentTo(["Removed X"]);
        await Assert.That(read.Content.Report.Metadata.MigrationSteps).IsEquivalentTo(["Do W"]);
        var intermediate = read.Content.IntermediateVersions.Single();
        await Assert.That(intermediate.VersionString).IsEqualTo("8.5.0");
        await Assert.That(intermediate.ReleasedAt).IsEqualTo(new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        await Assert.That(intermediate.ChangelogExcerpts).IsEquivalentTo(["notes"]);
        await Assert.That(read.Content.ManifestPaths).IsEquivalentTo(["src/App.csproj", "src/Other.csproj"]);
        await Assert.That(read.Content.SecurityAdvisories.Single()).IsEqualTo(advisory);
    }

    [Test]
    public async Task Upsert_SameKeyTwice_ReplacesTheRow()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        await _reports.UpsertAsync(Record(entry, "8.4.0", "8.6.0"), [], CancellationToken.None);

        await _reports.UpsertAsync(
            Record(entry, "8.4.0", "8.6.0", Severity.Critical), [], CancellationToken.None);

        var rows = await _reports.ListAsync(entry.Id, CancellationToken.None);
        await Assert.That(rows).Count().IsEqualTo(1);
        await Assert.That(rows[0].Severity).IsEqualTo("Critical");
    }

    [Test]
    public async Task Upsert_WithRetire_ReplacesTheSupersededRowsInOneStep()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        var older = Record(entry, "8.4.0", "8.5.0");
        var notice = Record(entry, "8.4.0", "8.4.0");
        await _reports.UpsertAsync(older, [], CancellationToken.None);
        await _reports.UpsertAsync(notice, [], CancellationToken.None);

        await _reports.UpsertAsync(Record(entry, "8.4.0", "8.6.0"), [older, notice], CancellationToken.None);

        var rows = await _reports.ListAsync(entry.Id, CancellationToken.None);
        await Assert.That(rows.Select(r => r.ToVersion)).IsEquivalentTo(["8.6.0"]);
    }

    [Test]
    public async Task Upsert_WhenTheInsertFails_KeepsTheRowsItWouldHaveRetired()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        var standing = Record(entry, "8.4.0", "8.5.0");
        await _reports.UpsertAsync(standing, [], CancellationToken.None);
        var unwritable = Record(entry, "8.4.0", "8.6.0") with { IntegrationId = Guid.NewGuid() };

        await Assert.That(async () => await _reports.UpsertAsync(unwritable, [standing], CancellationToken.None))
            .Throws<SqliteException>();

        var rows = await _reports.ListAsync(entry.Id, CancellationToken.None);
        await Assert.That(rows.Select(r => r.ToVersion)).IsEquivalentTo(["8.5.0"])
            .Because("the upsert is one transaction, so a replacement that fails to write must not take the old report with it");
    }

    [Test]
    public async Task List_JoinsTheIntegrationAndOrdersByIdentity()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var polly = await SeedIntegrationAsync("nuget", "Polly");
        var leftPad = await SeedIntegrationAsync("npm", "left-pad");
        await _reports.UpsertAsync(Record(polly, "8.4.0", "8.6.0"), [], CancellationToken.None);
        await _reports.UpsertAsync(Record(leftPad, "1.0.0", "1.3.0"), [], CancellationToken.None);

        var rows = await _reports.ListAsync(CancellationToken.None);

        await Assert.That(rows.Select(r => (r.Ecosystem, r.Identifier)))
            .IsEquivalentTo([("npm", "left-pad"), ("nuget", "Polly")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Upsert_ATransitiveReport_RoundTripsWithNoIntegration()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var record = Transitive("npm", "minimist", "1.2.5");

        await _reports.UpsertAsync(record, [], CancellationToken.None);

        var read = (await _reports.ListAsync(CancellationToken.None)).Single();
        await Assert.That(read with { Content = record.Content }).IsEqualTo(record);
        await Assert.That(read.IsTransitive).IsTrue();
    }

    [Test]
    public async Task DeletingAnIntegration_KeepsATransitiveReportOnTheSamePackage()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var lodash = await SeedIntegrationAsync("npm", "lodash");
        await _reports.UpsertAsync(Record(lodash, "4.17.21", "4.17.21"), [], CancellationToken.None);
        await _reports.UpsertAsync(Transitive("npm", "lodash", "4.17.15"), [], CancellationToken.None);

        await _store.DeleteIntegrationsAsync([lodash.Id], CancellationToken.None);

        var rows = await _reports.ListAsync(CancellationToken.None);
        await Assert.That(rows.Select(r => r.FromVersion)).IsEquivalentTo(["4.17.15"])
            .Because("a monorepo can declare lodash 4.17.21 while another lock pulls 4.17.15: two reports, two owners");
    }

    [Test]
    public async Task Delete_RemovesOnlyTheKeyedRow()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        var notice = Record(entry, "8.4.0", "8.4.0");
        await _reports.UpsertAsync(notice, [], CancellationToken.None);
        await _reports.UpsertAsync(Record(entry, "8.4.0", "8.6.0"), [], CancellationToken.None);

        await _reports.DeleteAsync(notice, CancellationToken.None);
        await Assert.That(async () => await _reports.DeleteAsync(notice, CancellationToken.None)).ThrowsNothing()
            .Because("a second delete of a missing key is not an error");

        var rows = await _reports.ListAsync(entry.Id, CancellationToken.None);
        await Assert.That(rows.Select(r => r.ToVersion)).IsEquivalentTo(["8.6.0"]);
    }

    [Test]
    public async Task DeletingTheIntegration_CascadesToItsReports()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        await _reports.UpsertAsync(Record(entry, "8.4.0", "8.6.0"), [], CancellationToken.None);

        await _store.DeleteIntegrationsAsync([entry.Id], CancellationToken.None);

        await Assert.That(await _reports.ListAsync(CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task Initialize_SchemaReset_RemovesTheRetiredReportsFolder()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var legacy = Path.Combine(_temp.Workspace.WorkspaceDirectory, "reports");
        Directory.CreateDirectory(Path.Combine(legacy, "suppressed"));
        await File.WriteAllTextAsync(Path.Combine(legacy, "nuget_Polly_8.4.0-to-8.6.0.md"), "# old\n");

        await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);
        await Assert.That(Directory.Exists(legacy)).IsTrue().Because("only a schema reset removes the old reports folder");

        await LowerSchemaVersionAsync();
        await new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);

        await Assert.That(Directory.Exists(legacy)).IsFalse()
            .Because("reports were once Markdown files under .ody/reports/, which nothing reads now");
        await Assert.That(Directory.Exists(_temp.Workspace.WorkspaceDirectory)).IsTrue();
    }

    private async Task LowerSchemaVersionAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={_temp.Workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE schema_version SET version = version - 1 WHERE id = 1;";
        await command.ExecuteNonQueryAsync();
    }

    private async Task<InventoryEntry> SeedIntegrationAsync(string ecosystem, string identifier)
    {
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        return await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = identifier,
            ResolvedVersion = "1.0.0",
            ResolvedFeedUrl = "https://api.nuget.org/v3/index.json",
            DiscoveredAt = now,
            UpdatedAt = now,
        }, CancellationToken.None);
    }

    [Test]
    public async Task UpsertMany_WritesEveryRecordAndRetiresInTheSameGo()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        await _reports.UpsertAsync(Record(entry, "8.4.0", "8.4.0"), [], CancellationToken.None);

        await _reports.UpsertAsync(
            [Record(entry, "8.4.0", "8.6.0"), Record(entry, "8.5.0", "8.5.0")],
            [Record(entry, "8.4.0", "8.4.0")],
            CancellationToken.None);

        var rows = await _reports.ListAsync(entry.Id, CancellationToken.None);
        await Assert.That(rows.Select(r => $"{r.FromVersion}->{r.ToVersion}"))
            .IsEquivalentTo(["8.4.0->8.6.0", "8.5.0->8.5.0"]);
    }

    [Test]
    public async Task UpsertMany_WhenALaterRecordFails_WritesNoneOfThem()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await SeedIntegrationAsync("nuget", "Polly");
        var orphan = Record(entry, "9.0.0", "9.0.0") with { IntegrationId = Guid.NewGuid() };

        await Assert.That(async () => await _reports.UpsertAsync(
                [Record(entry, "8.4.0", "8.6.0"), orphan], [], CancellationToken.None))
            .Throws<SqliteException>();

        await Assert.That(await _reports.ListAsync(entry.Id, CancellationToken.None)).IsEmpty()
            .Because("an update row without its paired standing row is the half-written state the transaction prevents");
    }

    private static ChangeReportRecord Transitive(string ecosystem, string identifier, string version) => new()
    {
        IntegrationId = null,
        Ecosystem = ecosystem,
        Identifier = identifier,
        FromVersion = version,
        ToVersion = version,
        GeneratedAt = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc),
        Content = new ChangeReportContent(
            DateTime.MinValue,
            new ChangeReportResult("Summary.", Severity.High, new ChangeReportMetadata([], [], [], [])),
            [],
            ["package-lock.json"],
            [new SecurityAdvisory("GHSA-1", "HIGH", null, "Proto pollution.", "1.2.6", "https://osv.dev/GHSA-1")]),
    };

    private static ChangeReportRecord Record(InventoryEntry entry, string from, string to, Severity severity = Severity.Low) => new()
    {
        IntegrationId = entry.Id,
        Ecosystem = entry.Ecosystem,
        Identifier = entry.Identifier,
        FromVersion = from,
        ToVersion = to,
        GeneratedAt = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc),
        Content = new ChangeReportContent(
            DateTime.MinValue,
            new ChangeReportResult("Summary.", severity, new ChangeReportMetadata([], [], [], [])),
            [],
            [],
            []),
    };
}
