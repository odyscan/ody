using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Store;
using static Odyssey.OpenCli.Tests.Store.SqliteLocalStoreSetup;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteLocalStoreTrackingTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-tests");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task DeleteIntegrationsAsync_CascadesToOccurrences()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var integration = await store.UpsertIntegrationAsync(
            SampleIntegration("Gone", "1.0.0"), CancellationToken.None);
        await store.ReplaceOccurrencesAsync(integration.Id,
            [new OccurrenceRecord { IntegrationId = integration.Id, ManifestPath = "gone.csproj", ResolvedVersion = "1.0.0", IsFrozen = false }],
            CancellationToken.None);

        var deleted = await store.DeleteIntegrationsAsync([integration.Id], CancellationToken.None);

        await Assert.That(deleted).IsEqualTo(1);
        await Assert.That(await store.ListOccurrencesAsync(integration.Id, CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task DeleteIntegrationsAsync_EmptyCollection_IsNoOp()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Kept", "1.0.0"), CancellationToken.None);

        var deleted = await store.DeleteIntegrationsAsync([], CancellationToken.None);

        await Assert.That(deleted).IsEqualTo(0);
        await Assert.That(await store.ListIntegrationsAsync(CancellationToken.None)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task DeleteIntegrationsAsync_DeletesOnlyTheGivenIds()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var gone = await store.UpsertIntegrationAsync(SampleIntegration("Gone", "1.0.0"), CancellationToken.None);
        var alsoGone = await store.UpsertIntegrationAsync(SampleIntegration("AlsoGone", "3.0.0"), CancellationToken.None);
        await store.UpsertIntegrationAsync(SampleIntegration("Kept", "2.0.0"), CancellationToken.None);

        var deleted = await store.DeleteIntegrationsAsync([gone.Id, alsoGone.Id], CancellationToken.None);

        await Assert.That(deleted).IsEqualTo(2);
        var remaining = await store.ListIntegrationsAsync(CancellationToken.None);
        await Assert.That(remaining.Select(i => i.Identifier)).IsEquivalentTo(["Kept"])
            .Because("with two ids, a mis-paired IN-list parameter leaves the wrong row");
    }

    [Test]
    public async Task SetTrackingAsync_FlipsIsTracked_AndReturnsCount()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var entry = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        var updated = await store.SetTrackingAsync([entry.Id], tracked: false, CancellationToken.None);

        await Assert.That(updated).IsEqualTo(1);
        var stored = await store.FindIntegrationByIdAsync(entry.Id, CancellationToken.None);
        await Assert.That(stored!.IsTracked).IsFalse();

        await store.SetTrackingAsync([entry.Id], tracked: true, CancellationToken.None);
        var retracked = await store.FindIntegrationByIdAsync(entry.Id, CancellationToken.None);
        await Assert.That(retracked!.IsTracked).IsTrue();
    }

    [Test]
    public async Task SetTrackingAsync_EmptyCollection_IsNoOp()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var entry = await store.UpsertIntegrationAsync(SampleIntegration("Kept", "1.0.0"), CancellationToken.None);

        var updated = await store.SetTrackingAsync([], tracked: false, CancellationToken.None);

        await Assert.That(updated).IsEqualTo(0);
        var stored = await store.FindIntegrationByIdAsync(entry.Id, CancellationToken.None);
        await Assert.That(stored!.IsTracked).IsTrue();
    }

    [Test]
    public async Task SetTrackingAsync_TouchesOnlyTheGivenIds()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var target = await store.UpsertIntegrationAsync(SampleIntegration("Target", "1.0.0"), CancellationToken.None);
        var alsoTarget = await store.UpsertIntegrationAsync(SampleIntegration("AlsoTarget", "3.0.0"), CancellationToken.None);
        var other = await store.UpsertIntegrationAsync(SampleIntegration("Other", "2.0.0"), CancellationToken.None);

        var updated = await store.SetTrackingAsync([target.Id, alsoTarget.Id], tracked: false, CancellationToken.None);

        await Assert.That(updated).IsEqualTo(2);
        await Assert.That((await store.FindIntegrationByIdAsync(target.Id, CancellationToken.None))!.IsTracked).IsFalse();
        await Assert.That((await store.FindIntegrationByIdAsync(alsoTarget.Id, CancellationToken.None))!.IsTracked).IsFalse();
        await Assert.That((await store.FindIntegrationByIdAsync(other.Id, CancellationToken.None))!.IsTracked).IsTrue()
            .Because("with two ids, a mis-paired IN-list parameter leaves the wrong row");
    }

    [Test]
    public async Task UpsertIntegrationAsync_NewIntegration_DefaultsToTracked()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(stored!.IsTracked).IsTrue();
    }

    [Test]
    public async Task UpsertIntegrationAsync_Rediscovery_PreservesUntracked()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        var first = await store.UpsertIntegrationAsync(SampleIntegration("Polly", "8.0.0"), CancellationToken.None);

        await SetTrackedRawAsync(first.Id, tracked: false);

        var rediscovered = SampleIntegration("Polly", "8.1.0") with { Id = Guid.NewGuid(), IsTracked = true };
        await store.UpsertIntegrationAsync(rediscovered, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "nuget", "Polly");
        await Assert.That(stored!.IsTracked).IsFalse();
        await Assert.That(stored.ResolvedVersion).IsEqualTo("8.1.0");
    }

    [Test]
    public async Task UpsertIntegrationAsync_Rediscovery_OverwritesMetadataButPreservesTracking()
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);

        var first = SampleIntegration("react", "18.3.1", ecosystem: "npm") with
        {
            Metadata = new JsonObject { ["npm"] = new JsonObject { ["lockFileType"] = "npm" } },
        };
        await store.UpsertIntegrationAsync(first, CancellationToken.None);
        await SetTrackedRawAsync(first.Id, tracked: false);

        var rediscovered = SampleIntegration("react", "18.3.1", ecosystem: "npm") with
        {
            Id = Guid.NewGuid(),
            IsTracked = true,
            Metadata = new JsonObject { ["npm"] = new JsonObject { ["lockFileType"] = "pnpm" } },
        };
        await store.UpsertIntegrationAsync(rediscovered, CancellationToken.None);

        var stored = await FindIntegrationAsync(store, "npm", "react");
        await Assert.That(stored!.Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("pnpm")
            .Because("metadata is rediscovered, so it is overwritten");
        await Assert.That(stored.IsTracked).IsFalse().Because("is_tracked is user intent, so it is kept");
    }

    private async Task SetTrackedRawAsync(Guid id, bool tracked)
    {
        await using var connection = new SqliteConnection(_temp.ConnectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE integrations SET is_tracked = $t WHERE id = $id;";
        cmd.Parameters.AddWithValue("$t", tracked ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", id.ToString("D"));
        await cmd.ExecuteNonQueryAsync();
    }
}
