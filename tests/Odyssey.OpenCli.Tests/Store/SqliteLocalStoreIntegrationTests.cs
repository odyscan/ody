using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;
using static Odyssey.OpenCli.Tests.Store.SqliteLocalStoreSetup;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteLocalStoreIntegrationTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-tests");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task UpsertIntegrationAsync_InsertsThenReturnsViaList()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var entry = SampleIntegration("Newtonsoft.Json", "13.0.3");
        await store.UpsertIntegrationAsync(entry, CancellationToken.None);

        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);

        await Assert.That(integrations).Count().IsEqualTo(1);
        await Assert.That(integrations[0].Identifier).IsEqualTo("Newtonsoft.Json");
        await Assert.That(integrations[0].ResolvedVersion).IsEqualTo("13.0.3");
        await Assert.That(integrations[0].Id).IsEqualTo(entry.Id);
    }

    [Test]
    public async Task UpsertIntegrationAsync_PersistsResolvedFeedUrl()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var entry = SampleIntegration("Acme.Internal", "1.0.0") with
        {
            ResolvedFeedUrl = "https://nuget.acme.internal/v3/index.json",
        };
        await store.UpsertIntegrationAsync(entry, CancellationToken.None);

        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);

        await Assert.That(integrations[0].ResolvedFeedUrl)
            .IsEqualTo("https://nuget.acme.internal/v3/index.json");
    }

    [Test]
    public async Task UpsertIntegrationAsync_DefaultFeed_PersistsEmptyByDefault()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        await store.UpsertIntegrationAsync(SampleIntegration("Newtonsoft.Json", "13.0.3"), CancellationToken.None);

        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);

        await Assert.That(integrations[0].ResolvedFeedUrl).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task UpsertIntegrationAsync_OnDuplicateKey_UpdatesResolvedFeedUrl()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var first = SampleIntegration("Serilog", "3.1.0") with { ResolvedFeedUrl = "https://old.feed/index.json" };
        await store.UpsertIntegrationAsync(first, CancellationToken.None);

        var second = first with
        {
            ResolvedFeedUrl = "https://new.feed/index.json",
            UpdatedAt = first.UpdatedAt.AddMinutes(5),
        };
        await store.UpsertIntegrationAsync(second, CancellationToken.None);

        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);

        await Assert.That(integrations).Count().IsEqualTo(1);
        await Assert.That(integrations[0].ResolvedFeedUrl).IsEqualTo("https://new.feed/index.json");
    }

    [Test]
    public async Task UpsertIntegrationAsync_OnDuplicateKey_UpdatesResolvedVersion()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var first = SampleIntegration("Serilog", "3.1.0");
        await store.UpsertIntegrationAsync(first, CancellationToken.None);

        var second = first with
        {
            ResolvedVersion = "4.0.0",
            UpdatedAt = first.UpdatedAt.AddMinutes(5),
        };
        await store.UpsertIntegrationAsync(second, CancellationToken.None);

        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);

        await Assert.That(integrations).Count().IsEqualTo(1);
        await Assert.That(integrations[0].ResolvedVersion).IsEqualTo("4.0.0");
    }

    [Test]
    public async Task FindIntegrationByIdAsync_ReturnsMatchByPersistedId()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var stored = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Serilog", "3.1.0"), CancellationToken.None);

        var match = await store.FindIntegrationByIdAsync(stored.Id, CancellationToken.None);

        await Assert.That(match).IsNotNull();
        await Assert.That(match!.Identifier).IsEqualTo("Polly");
        await Assert.That(match.Id).IsEqualTo(stored.Id);
    }

    [Test]
    public async Task FindIntegrationByIdAsync_UnknownId_ReturnsNull()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var match = await store.FindIntegrationByIdAsync(Guid.NewGuid(), CancellationToken.None);

        await Assert.That(match).IsNull();
    }

    [Test]
    public async Task UpsertIntegrationAsync_NullResolvedVersion_RoundTripsAsNull()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var entry = SampleIntegration("react", "ignored", ecosystem: "npm") with { ResolvedVersion = null };
        await store.UpsertIntegrationAsync(entry, CancellationToken.None);

        var integrations = await store.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(integrations[0].ResolvedVersion).IsNull();
    }

    [Test]
    public async Task ListIntegrationsAsync_WithFilter_ScopesByEcosystemAndName()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Microsoft.Extensions.Http", "10.0.0"), CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Serilog", "3.1.0"), CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("react", "18.2.0", ecosystem: "npm"), CancellationToken.None);

        var nugetMicrosoft = await store.ListIntegrationsAsync(
            new DiscoveryFilter(["nuget"], "microsoft.*"), CancellationToken.None);

        await Assert.That(nugetMicrosoft.Select(i => i.Identifier)).IsEquivalentTo(["Microsoft.Extensions.Http"]);
    }

    [Test]
    public async Task UpsertIntegrationAsync_LocalKindDateTime_RoundTripsAsSameInstant()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var localNow = new DateTime(2026, 5, 23, 12, 0, 0, DateTimeKind.Local);
        var entry = SampleIntegration("Polly", "8.0.0") with
        {
            DiscoveredAt = localNow,
            UpdatedAt = localNow,
        };

        await store.UpsertIntegrationAsync(entry, CancellationToken.None);

        var fetched = (await store.ListIntegrationsAsync(CancellationToken.None))[0];
        await Assert.That(fetched.DiscoveredAt.ToUniversalTime()).IsEqualTo(localNow.ToUniversalTime());
        await Assert.That(fetched.UpdatedAt.ToUniversalTime()).IsEqualTo(localNow.ToUniversalTime());
    }

    [Test]
    public async Task UpsertIntegrationAsync_UnspecifiedKindDateTime_Throws()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var ambiguous = new DateTime(2026, 5, 23, 12, 0, 0, DateTimeKind.Unspecified);
        var entry = SampleIntegration("Polly", "8.0.0") with
        {
            DiscoveredAt = ambiguous,
            UpdatedAt = ambiguous,
        };

        await Assert.That(async () => await store.UpsertIntegrationAsync(entry, CancellationToken.None))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task UpsertIntegrationAsync_OnConflict_ReturnsStoredId()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var first = SampleIntegration("Polly", "8.0.0");
        var firstStored = await store.UpsertIntegrationAsync(first, CancellationToken.None);
        await Assert.That(firstStored.Id).IsEqualTo(first.Id);

        var rediscovered = SampleIntegration("Polly", "8.1.0") with { Id = Guid.NewGuid() };
        await Assert.That(rediscovered.Id).IsNotEqualTo(first.Id);

        var stored = await store.UpsertIntegrationAsync(rediscovered, CancellationToken.None);

        await Assert.That(stored.Id).IsEqualTo(first.Id)
            .Because("the same (ecosystem, identifier) under a new Guid gets the existing id back, so later writes pass "
                + "the foreign key");
        await Assert.That(stored.Id).IsNotEqualTo(rediscovered.Id);
        await Assert.That(stored.ResolvedVersion).IsEqualTo("8.1.0");
    }

    [Test]
    public async Task UpsertIntegrationAsync_PersistsMetadata_RoundTrips()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var bag = new JsonObject { ["npm"] = new JsonObject { ["lockFileType"] = "pnpm" } };
        var entry = SampleIntegration("react", "18.3.1", ecosystem: "npm") with { Metadata = bag };
        await store.UpsertIntegrationAsync(entry, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "npm", "react");
        await Assert.That(stored!.Metadata).IsNotNull();
        await Assert.That(JsonNode.DeepEquals(stored.Metadata, bag)).IsTrue();
    }

    [Test]
    public async Task UpsertIntegrationAsync_UnspecifiedDiscoveredAt_Throws()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var entry = SampleIntegration("Polly", "8.4.0") with
        {
            DiscoveredAt = new DateTime(2026, 5, 23, 9, 0, 0, DateTimeKind.Unspecified),
        };

        await Assert.That(async () => await store.UpsertIntegrationAsync(entry, CancellationToken.None))
            .Throws<ArgumentException>();
    }
}
