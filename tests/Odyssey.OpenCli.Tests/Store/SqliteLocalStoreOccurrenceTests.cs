using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Store;
using static Odyssey.OpenCli.Tests.Store.SqliteLocalStoreSetup;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteLocalStoreOccurrenceTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-tests");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task ReplaceOccurrencesAsync_PersistsOccurrences_ListReturnsThemOrderedByManifest()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var integration = await store.UpsertIntegrationAsync(SampleIntegration("Serilog", "4.0.0"), CancellationToken.None);
        await store.ReplaceOccurrencesAsync(integration.Id,
        [
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/B/B.csproj", Constraint = null, ResolvedVersion = "4.0.0", IsFrozen = false },
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/A/A.csproj", Constraint = "[4.0.0]", ResolvedVersion = "4.0.0", IsFrozen = true },
        ], CancellationToken.None);

        var occurrences = await store.ListOccurrencesAsync(integration.Id, CancellationToken.None);

        await Assert.That(occurrences).Count().IsEqualTo(2);
        await Assert.That(occurrences[0].ManifestPath).IsEqualTo("src/A/A.csproj");
        await Assert.That(occurrences[0].Constraint).IsEqualTo("[4.0.0]");
        await Assert.That(occurrences[1].ManifestPath).IsEqualTo("src/B/B.csproj");
    }

    [Test]
    public async Task ReplaceOccurrencesAsync_ReplacesPriorOccurrences()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var integration = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);
        await store.ReplaceOccurrencesAsync(integration.Id,
            [new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "old.csproj", ResolvedVersion = "8.0.0", IsFrozen = false }],
            CancellationToken.None);
        await store.ReplaceOccurrencesAsync(integration.Id,
            [new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "new.csproj", ResolvedVersion = "8.0.0", IsFrozen = false }],
            CancellationToken.None);

        var occurrences = await store.ListOccurrencesAsync(integration.Id, CancellationToken.None);

        await Assert.That(occurrences).Count().IsEqualTo(1);
        await Assert.That(occurrences[0].ManifestPath).IsEqualTo("new.csproj");
    }

    [Test]
    public async Task ReplaceOccurrencesAsync_PersistsIsFrozenAndMetadata_RoundTrips()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var integration = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.4.0"), CancellationToken.None);

        var bag = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0", "net8.0") } };
        await store.ReplaceOccurrencesAsync(integration.Id,
            [new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/App.csproj", Constraint = "[8.4.0]", ResolvedVersion = "8.4.0", IsFrozen = true, Metadata = bag }],
            CancellationToken.None);

        var occurrences = await store.ListOccurrencesAsync(integration.Id, CancellationToken.None);

        await Assert.That(occurrences).Count().IsEqualTo(1);
        await Assert.That(occurrences[0].IsFrozen).IsTrue();
        await Assert.That(occurrences[0].Metadata).IsNotNull();
        await Assert.That(JsonNode.DeepEquals(occurrences[0].Metadata, bag)).IsTrue()
            .Because("JsonObject equality is reference-based, so the bag is compared structurally");
    }

    [Test]
    public async Task ReplaceOccurrencesAsync_NullMetadata_RoundTripsAsNullWithIsFrozenFalse()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var integration = await store.UpsertIntegrationAsync(SampleIntegration("react", "ignored", ecosystem: "npm"), CancellationToken.None);

        await store.ReplaceOccurrencesAsync(integration.Id,
            [new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "web/package.json", Constraint = "^19.0.0", ResolvedVersion = null, IsFrozen = false }],
            CancellationToken.None);

        var occurrences = await store.ListOccurrencesAsync(integration.Id, CancellationToken.None);
        await Assert.That(occurrences[0].IsFrozen).IsFalse();
        await Assert.That(occurrences[0].Metadata).IsNull();
    }

    [Test]
    public async Task ReplaceOccurrencesAsync_SameManifestDifferentVersions_KeepsBothRows()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var integration = await store.UpsertIntegrationAsync(SampleIntegration("Newtonsoft.Json", "12.0.3"), CancellationToken.None);

        await store.ReplaceOccurrencesAsync(integration.Id,
        [
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/App.csproj", Constraint = "[12.0.3]", ResolvedVersion = "12.0.3", IsFrozen = true },
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/App.csproj", Constraint = "13.0.*", ResolvedVersion = "13.0.1", IsFrozen = false },
        ], CancellationToken.None);

        var occurrences = await store.ListOccurrencesAsync(integration.Id, CancellationToken.None);
        await Assert.That(occurrences).Count().IsEqualTo(2)
            .Because("conditional PackageReferences are two occurrences in one manifest");
        await Assert.That(occurrences[0].Constraint).IsEqualTo("[12.0.3]")
            .Because("insert order keeps the JSON review output stable");
        await Assert.That(occurrences[0].ResolvedVersion).IsEqualTo("12.0.3");
        await Assert.That(occurrences[0].IsFrozen).IsTrue();
        await Assert.That(occurrences[1].Constraint).IsEqualTo("13.0.*");
        await Assert.That(occurrences[1].ResolvedVersion).IsEqualTo("13.0.1");
        await Assert.That(occurrences[1].IsFrozen).IsFalse()
            .Because("collapsing mixed frozen flags would report the integration as fully frozen and hide an update report");
    }

    /// <summary>Paths out of order and three sharing one path, so ordering by only one key would fail.</summary>
    [Test]
    public async Task ListOccurrencesAsync_ManifestsInterleaved_SortsByPathThenInsertionOrder()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var integration = await store.UpsertIntegrationAsync(SampleIntegration("Newtonsoft.Json", "12.0.3"), CancellationToken.None);

        await store.ReplaceOccurrencesAsync(integration.Id,
        [
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/B.csproj", Constraint = "13.0.1", ResolvedVersion = "13.0.1", IsFrozen = false },
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/A.csproj", Constraint = "[12.0.3]", ResolvedVersion = "12.0.3", IsFrozen = true },
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/A.csproj", Constraint = "13.0.*", ResolvedVersion = "13.0.1", IsFrozen = false },
            new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "src/A.csproj", Constraint = "12.0.*", ResolvedVersion = "12.0.3", IsFrozen = false },
        ], CancellationToken.None);

        var occurrences = await store.ListOccurrencesAsync(integration.Id, CancellationToken.None);
        await Assert.That(occurrences).Count().IsEqualTo(4);
        await Assert.That(occurrences[0].ManifestPath).IsEqualTo("src/A.csproj");
        await Assert.That(occurrences[0].Constraint).IsEqualTo("[12.0.3]");
        await Assert.That(occurrences[1].ManifestPath).IsEqualTo("src/A.csproj");
        await Assert.That(occurrences[1].Constraint).IsEqualTo("13.0.*");
        await Assert.That(occurrences[2].ManifestPath).IsEqualTo("src/A.csproj");
        await Assert.That(occurrences[2].Constraint).IsEqualTo("12.0.*");
        await Assert.That(occurrences[3].ManifestPath).IsEqualTo("src/B.csproj");
        await Assert.That(occurrences[3].Constraint).IsEqualTo("13.0.1");
    }
}
