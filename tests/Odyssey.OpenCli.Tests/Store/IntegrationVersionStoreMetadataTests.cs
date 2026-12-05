using System.Text.Json.Nodes;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

/// <summary>
/// The bag a scan reads for each stored version through <see cref="IntegrationVersionStore.GetVersionMetadataAsync"/>.
/// </summary>
public sealed class IntegrationVersionStoreMetadataTests : IDisposable
{
    private const string Version = "1.0.0";

    private readonly LocalScanStoreFixture _fixture = new();
    private readonly CapturingLogger<IntegrationVersionStore> _logger = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task GetVersionMetadataAsync_StoredBag_ReadsAsThatBag()
    {
        const string stored = """{"npm":{"isDeprecated":true,"license":"MIT"}}""";

        var bag = await StoreAndReadAsync(stored);

        await Assert.That(JsonNode.DeepEquals(bag, JsonNode.Parse(stored))).IsTrue();
        await Assert.That(_logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task GetVersionMetadataAsync_NoStoredBag_ReadsAsNoBag()
    {
        var bag = await StoreAndReadAsync(null);

        await Assert.That(bag).IsNull();
        await Assert.That(_logger.Warnings).IsEmpty();
    }

    [Test]
    [Arguments("{not json", "Version metadata is not valid JSON; reading it as empty.")]
    [Arguments("[1, 2]", "Version metadata is JsonArray, not a JSON object; reading it as empty.")]
    public async Task GetVersionMetadataAsync_UnreadableStoredBag_ReadsAsNoBagAndWarns(string stored, string warning)
    {
        var bag = await StoreAndReadAsync(stored);

        await Assert.That(bag).IsNull().Because("one bad row must not stop a scan, so it reads as no bag");
        await Assert.That(_logger.Warnings).IsEquivalentTo([warning]);
    }

    [Test]
    public async Task ApplyRestatementsAsync_OntoAnUnreadableStoredBag_WarnsAndWritesTheRestatedBag()
    {
        var (entryId, versionId) = await StoreAsync("{not json");
        var restated = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        await new IntegrationVersionStore(_fixture.Connection, _logger).ApplyRestatementsAsync(
            entryId, [new VersionRestatement(versionId, restated)], CancellationToken.None);

        var row = await _fixture.Versions.GetVersionByIdAsync(versionId, CancellationToken.None);
        await Assert.That(row!.Metadata).IsEqualTo(restated.ToJsonString());
        await Assert.That(_logger.Warnings).IsEquivalentTo(
                ["Version metadata is not valid JSON; starting over and dropping the stored value."])
            .Because("only the store holds the stored text, so it is the one that warns when a write drops it");
    }

    private async Task<JsonObject?> StoreAndReadAsync(string? metadata)
    {
        var (entryId, _) = await StoreAsync(metadata);

        var store = new IntegrationVersionStore(_fixture.Connection, _logger);
        var rows = await store.GetVersionMetadataAsync(entryId, [Version], CancellationToken.None);

        return rows[Version].Metadata;
    }

    private async Task<(Guid EntryId, Guid VersionId)> StoreAsync(string? metadata)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", Version));
        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var version = new IntegrationVersion(Guid.NewGuid(), Version, releasedAt, "notes", metadata);
        await _fixture.Versions.PersistVersionsAndTransitionsAsync(entry.Id, [version], [], CancellationToken.None);
        return (entry.Id, version.Id);
    }
}
