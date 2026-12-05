using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Store;

/// <summary>
/// A report's registry standing is stored as its word in the content JSON, and a stored word outside the
/// closed set reads back as no standing.
/// </summary>
public sealed class ChangeReportStoreStandingTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly SqliteLocalStore _store;
    private readonly ChangeReportStore _reports;

    public ChangeReportStoreStandingTests()
    {
        _temp = TempWorkspace.Create("odyssey-change-report-standing");
        var connection = new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance);
        _store = new SqliteLocalStore(connection);
        _reports = new ChangeReportStore(connection);
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Upsert_AReportOnAStanding_StoresTheWordAndReadsItBack()
    {
        var entry = await SeedIntegrationAsync();

        await _reports.UpsertAsync(OnStanding(entry, RegistryStanding.Delisted), [], CancellationToken.None);

        await Assert.That(await StoredContentAsync()).Contains("\"Standing\":\"delisted\"");
        var read = (await _reports.ListAsync(entry.Id, CancellationToken.None)).Single();
        await Assert.That(read.Content.Standing).IsEqualTo(RegistryStanding.Delisted);
        await Assert.That(read.CarriesStanding).IsTrue();
    }

    [Test]
    public async Task Upsert_AReportOnNoStanding_StoresAnEmptyWord()
    {
        var entry = await SeedIntegrationAsync();

        await _reports.UpsertAsync(OnStanding(entry), [], CancellationToken.None);

        await Assert.That(await StoredContentAsync()).Contains("\"Standing\":\"\"");
        var read = (await _reports.ListAsync(entry.Id, CancellationToken.None)).Single();
        await Assert.That(read.CarriesStanding).IsFalse();
    }

    [Test]
    [Arguments("\"Standing\":\"withdrawn\"")]
    [Arguments("\"Standing\":\"Delisted\"")]
    [Arguments("\"Standing\":null")]
    public async Task List_AStoredWordOutsideTheClosedSet_ReadsAsNoStanding(string stored)
    {
        var entry = await SeedIntegrationAsync();
        await _reports.UpsertAsync(OnStanding(entry, RegistryStanding.Delisted), [], CancellationToken.None);
        await ExecuteAsync($"UPDATE change_reports SET content = replace(content, '\"Standing\":\"delisted\"', '{stored}');");

        var read = (await _reports.ListAsync(entry.Id, CancellationToken.None)).Single();

        await Assert.That(read.CarriesStanding).IsFalse();
    }

    [Test]
    [Arguments("\"Standing\":7")]
    [Arguments("\"Standing\":{}")]
    public async Task List_AStoredStandingThatIsNotAString_Throws(string stored)
    {
        var entry = await SeedIntegrationAsync();
        await _reports.UpsertAsync(OnStanding(entry, RegistryStanding.Delisted), [], CancellationToken.None);
        await ExecuteAsync($"UPDATE change_reports SET content = replace(content, '\"Standing\":\"delisted\"', '{stored}');");

        await Assert.That(async () => await _reports.ListAsync(entry.Id, CancellationToken.None)).Throws<JsonException>()
            .Because("a stored standing is always a string; anything else is a corrupt row, refused as a string property was");
    }

    private static ChangeReportRecord OnStanding(InventoryEntry entry, RegistryStanding? standing = null) =>
        ChangeReportRecord.OnCurrentVersion(
            entry.Id, entry.Ecosystem, entry.Identifier, "1.0.0", new("Summary.", Severity.Medium, [], []) { Standing = standing });

    private async Task<InventoryEntry> SeedIntegrationAsync()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        return await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = "nuget",
            Identifier = "Polly",
            ResolvedVersion = "1.0.0",
            ResolvedFeedUrl = "https://api.nuget.org/v3/index.json",
            DiscoveredAt = now,
            UpdatedAt = now,
        }, CancellationToken.None);
    }

    private async Task<string> StoredContentAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={_temp.Workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT content FROM change_reports;";
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_temp.Workspace.DatabasePath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
