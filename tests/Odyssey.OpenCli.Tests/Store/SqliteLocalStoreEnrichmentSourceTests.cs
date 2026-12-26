using Microsoft.Data.Sqlite;
using Odyssey.OpenCli.Store;
using EnrichmentSource = Odyssey.Abstractions.Scanner.DiscoveredEnrichmentSource;
using static Odyssey.OpenCli.Tests.Store.SqliteLocalStoreSetup;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteLocalStoreEnrichmentSourceTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-tests");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task SaveEnrichmentSourcesAsync_PersistsSources_ListReturnsThemOrderedByUrl()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Serilog", "4.0.0");

        await store.SaveEnrichmentSourcesAsync(integration.Id,
        [
            new EnrichmentSource(ScanSourceType.Changelog, "https://github.com/serilog/serilog/blob/main/CHANGELOG.md", "Changelog", "", true),
            new EnrichmentSource(ScanSourceType.GitHubReleases, "https://github.com/serilog/serilog/releases", "GitHub Releases", "", false),
        ], new DateTime(2026, 6, 16, 8, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var sources = await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None);

        await Assert.That(sources).Count().IsEqualTo(2);
        await Assert.That(sources[0].Url).IsEqualTo("https://github.com/serilog/serilog/blob/main/CHANGELOG.md");
        await Assert.That(sources[1].Url).IsEqualTo("https://github.com/serilog/serilog/releases");
    }

    [Test]
    public async Task SaveEnrichmentSourcesAsync_RoundTripsAllFields()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");

        var source = new EnrichmentSource(ScanSourceType.Rss, "https://example.com/feed.xml", "Release Feed", "Atom feed for releases", true)
        {
            FirstVersion = "2.0.0",
            EndVersion = "3.0.0",
        };
        await store.SaveEnrichmentSourcesAsync(integration.Id, [source], DateTime.UtcNow, CancellationToken.None);

        var stored = (await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None))[0];
        await Assert.That(stored.Type.Word).IsEqualTo("rss");
        await Assert.That(stored.Url).IsEqualTo("https://example.com/feed.xml");
        await Assert.That(stored.Name).IsEqualTo("Release Feed");
        await Assert.That(stored.Description).IsEqualTo("Atom feed for releases");
        await Assert.That(stored.IsVerified).IsTrue();
        await Assert.That(stored.FirstVersion).IsEqualTo("2.0.0");
        await Assert.That(stored.EndVersion).IsEqualTo("3.0.0");
    }

    [Test]
    public async Task SaveEnrichmentSourcesAsync_StampsDiscoveredAtOnIntegration()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Serilog", "4.0.0");

        var stamp = new DateTime(2026, 6, 16, 9, 30, 0, DateTimeKind.Utc);
        await store.SaveEnrichmentSourcesAsync(integration.Id,
            [new EnrichmentSource(ScanSourceType.GitHubReleases, "https://github.com/serilog/serilog/releases", "GitHub Releases", "", false)],
            stamp, CancellationToken.None);

        var stored = await store.FindIntegrationByIdAsync(integration.Id, CancellationToken.None);
        await Assert.That(stored!.EnrichmentSourcesDiscoveredAt).IsEqualTo(stamp);
    }

    [Test]
    public async Task SaveEnrichmentSourcesAsync_ZeroSources_StillStampsAndClearsPrior()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        await store.SaveEnrichmentSourcesAsync(integration.Id,
            [new EnrichmentSource(ScanSourceType.GitHubReleases, "https://github.com/App-vNext/Polly/releases", "GitHub Releases", "", false)],
            new DateTime(2026, 6, 16, 8, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var stamp = new DateTime(2026, 6, 16, 10, 0, 0, DateTimeKind.Utc);
        await store.SaveEnrichmentSourcesAsync(integration.Id, [], stamp, CancellationToken.None);

        await Assert.That(await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None)).IsEmpty();
        var stored = await store.FindIntegrationByIdAsync(integration.Id, CancellationToken.None);
        await Assert.That(stored!.EnrichmentSourcesDiscoveredAt).IsEqualTo(stamp);
    }

    [Test]
    public async Task SaveEnrichmentSourcesAsync_ReplacesPriorSources()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");

        await store.SaveEnrichmentSourcesAsync(integration.Id,
            [new EnrichmentSource(ScanSourceType.GitHubReleases, "https://old.example/releases", "Old", "", false)],
            DateTime.UtcNow, CancellationToken.None);
        await store.SaveEnrichmentSourcesAsync(integration.Id,
            [new EnrichmentSource(ScanSourceType.Changelog, "https://new.example/CHANGELOG.md", "New", "", true)],
            DateTime.UtcNow, CancellationToken.None);

        var sources = await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None);
        await Assert.That(sources).Count().IsEqualTo(1);
        await Assert.That(sources[0].Url).IsEqualTo("https://new.example/CHANGELOG.md");
    }

    [Test]
    public async Task SaveEnrichmentSourcesAsync_CascadesOnIntegrationDelete()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Gone", "1.0.0");
        await store.SaveEnrichmentSourcesAsync(integration.Id,
            [Releases()],
            DateTime.UtcNow, CancellationToken.None);

        await store.DeleteIntegrationsAsync([integration.Id], CancellationToken.None);

        await Assert.That(await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task SaveEnrichmentSourcesAsync_DuplicateUrlsInBatch_CollapseToOneRow()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");

        await store.SaveEnrichmentSourcesAsync(integration.Id,
        [
            new EnrichmentSource(ScanSourceType.GitHubReleases, "https://example/releases", "First", "", false),
            new EnrichmentSource(ScanSourceType.Changelog, "https://example/releases", "Second", "won", true),
        ], DateTime.UtcNow, CancellationToken.None);

        var sources = await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None);
        await Assert.That(sources).Count().IsEqualTo(1);
        await Assert.That(sources[0].Description).IsEqualTo("won").Because("the last write wins on the (integration_id, url) key");
    }

    [Test]
    public async Task UpsertIntegrationAsync_NewIntegration_HasNullEnrichmentStamp()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");

        var fetched = await store.FindIntegrationByIdAsync(integration.Id, CancellationToken.None);
        await Assert.That(fetched!.EnrichmentSourcesDiscoveredAt).IsNull();
    }

    [Test]
    public async Task UpsertIntegrationAsync_Rediscovery_PreservesEnrichmentStamp()
    {
        var (store, first) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");

        var stamp = new DateTime(2026, 6, 16, 9, 0, 0, DateTimeKind.Utc);
        await store.SaveEnrichmentSourcesAsync(first.Id,
            [Releases()],
            stamp, CancellationToken.None);

        var rediscovered = SampleIntegration("Polly", "8.1.0") with { Id = Guid.NewGuid() };
        await store.UpsertIntegrationAsync(rediscovered, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(stored!.EnrichmentSourcesDiscoveredAt).IsEqualTo(stamp);
        await Assert.That(stored.ResolvedVersion).IsEqualTo("8.1.0");
    }

    [Test]
    public async Task UpsertIntegrationAsync_ReturnedEntry_CarriesPersistedEnrichmentStamp()
    {
        var (store, first) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        await Assert.That(first.EnrichmentSourcesDiscoveredAt).IsNull();

        var stamp = new DateTime(2026, 6, 16, 9, 0, 0, DateTimeKind.Utc);
        await store.SaveEnrichmentSourcesAsync(first.Id,
            [Releases()],
            stamp, CancellationToken.None);

        var rediscovered = SampleIntegration("Polly", "8.1.0") with { Id = Guid.NewGuid() };
        var returned = await store.UpsertIntegrationAsync(rediscovered, CancellationToken.None);

        await Assert.That(returned.EnrichmentSourcesDiscoveredAt).IsEqualTo(stamp)
            .Because("the returned entry carries the stored stamp, so a caller need not read again");
    }

    [Test]
    [Arguments("8.0.0", true)]
    [Arguments("8.1.0", false)]
    public async Task UpsertIntegrationAsync_NothingFound_KeepsTheStampOnlyWhileTheVersionStays(string version, bool kept)
    {
        var (store, first) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        var stamp = new DateTime(2026, 6, 16, 9, 0, 0, DateTimeKind.Utc);
        await store.SaveEnrichmentSourcesAsync(first.Id, [], stamp, CancellationToken.None);

        await store.UpsertIntegrationAsync(SampleIntegration("Polly", version) with { Id = Guid.NewGuid() }, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(stored!.EnrichmentSourcesDiscoveredAt).IsEqualTo(kept ? stamp : null);
        await Assert.That(stored.HasEnrichmentSources).IsFalse();
    }

    [Test]
    public async Task MarkNoEnrichmentSourcesFoundAsync_NoSources_StampsTheIntegration()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        var stamp = new DateTime(2026, 6, 16, 9, 0, 0, DateTimeKind.Utc);

        await store.MarkNoEnrichmentSourcesFoundAsync(integration.Id, stamp, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(stored!.EnrichmentSourcesDiscoveredAt).IsEqualTo(stamp);
    }

    /// <summary>Two scans can share a workspace; the one that found nothing may finish last.</summary>
    [Test]
    public async Task MarkNoEnrichmentSourcesFoundAsync_SourcesSavedMeanwhile_KeepsThemAndTheirStamp()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        var saved = new DateTime(2026, 6, 16, 9, 0, 0, DateTimeKind.Utc);
        await store.SaveEnrichmentSourcesAsync(integration.Id, [Releases()], saved, CancellationToken.None);

        await store.MarkNoEnrichmentSourcesFoundAsync(integration.Id, saved.AddMinutes(1), CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(stored!.EnrichmentSourcesDiscoveredAt).IsEqualTo(saved);
        await Assert.That(await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task ListIntegrationsAsync_SourcesSaved_SaysTheIntegrationHasSources()
    {
        var (store, first) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        await store.SaveEnrichmentSourcesAsync(first.Id,
            [Releases()],
            DateTime.UtcNow, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");

        await Assert.That(stored!.HasEnrichmentSources).IsTrue();
    }

    [Test]
    public async Task ListEnrichmentSourcesAsync_StoredWordOutsideTheSet_IsSkipped()
    {
        var (store, integration) = await CreateStoreWithIntegrationAsync("Polly", "8.0.0");
        await store.SaveEnrichmentSourcesAsync(integration.Id,
        [
            new EnrichmentSource(ScanSourceType.GitHubReleases, "https://example/releases", "GitHub Releases", "", false),
        ], DateTime.UtcNow, CancellationToken.None);
        await using (var connection = new SqliteConnection($"Data Source={_temp.Workspace.DatabasePath}"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE enrichment_sources SET type = 'GitHubReleases';";
            await command.ExecuteNonQueryAsync();
        }

        var sources = await store.ListEnrichmentSourcesAsync(integration.Id, CancellationToken.None);

        await Assert.That(sources).IsEmpty().Because("an older build stored the PascalCase spelling, which is no type now");
    }

    private async Task<(SqliteLocalStore Store, InventoryEntry Integration)> CreateStoreWithIntegrationAsync(
        string name, string version, string ecosystem = "nuget")
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace));
        await store.InitializeAsync(CancellationToken.None);
        var integration = await store.UpsertIntegrationAsync(SampleIntegration(name, version, ecosystem), CancellationToken.None);
        return (store, integration);
    }

    private static EnrichmentSource Releases() =>
        new(ScanSourceType.GitHubReleases, "https://example/releases", "GitHub Releases", "", false);
}
