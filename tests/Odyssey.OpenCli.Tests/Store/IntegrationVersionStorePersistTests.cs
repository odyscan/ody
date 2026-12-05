using System.Text.Json.Nodes;
using Odyssey.Orchestration.Scanning.Models;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

/// <summary>
/// What <see cref="OpenCli.Store.IntegrationVersionStore.PersistVersionsAndTransitionsAsync"/> writes.
/// </summary>
public sealed class IntegrationVersionStorePersistTests : IDisposable
{
    private readonly LocalScanStoreFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task PersistVersionsAndTransitionsAsync_NullReleaseNotes_StoresThemEmpty()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        var version = new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow, ReleaseNotes: null!, Metadata: null);

        await _fixture.Versions.PersistVersionsAndTransitionsAsync(entry.Id, [version], [], CancellationToken.None);

        var row = await _fixture.Versions.GetVersionByIdAsync(version.Id, CancellationToken.None);
        await Assert.That(row!.ReleaseNotes).IsEqualTo(string.Empty)
            .Because("the column is NOT NULL, so null notes passed past the type are stored as empty");
    }

    [Test]
    public async Task ApplyRestatementsAsync_ARowThatIsGone_IsSkipped()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        var version = new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow, "notes", Metadata: null);
        await _fixture.Versions.PersistVersionsAndTransitionsAsync(entry.Id, [version], [], CancellationToken.None);
        var restated = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        await _fixture.Versions.ApplyRestatementsAsync(
            entry.Id,
            [new VersionRestatement(Guid.NewGuid(), restated), new VersionRestatement(version.Id, restated)],
            CancellationToken.None);

        var row = await _fixture.Versions.GetVersionByIdAsync(version.Id, CancellationToken.None);
        await Assert.That(row!.Metadata).IsEqualTo(restated.ToJsonString())
            .Because("a restatement for a row deleted after the scan read it is skipped, and the other rows still get theirs");
    }

    [Test]
    public async Task ApplyRestatementsAsync_NoRestatements_ChangesNothing()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        var version = new IntegrationVersion(Guid.NewGuid(), "1.0.0", DateTime.UtcNow, "notes", "{}");
        await _fixture.Versions.PersistVersionsAndTransitionsAsync(entry.Id, [version], [], CancellationToken.None);

        await _fixture.Versions.ApplyRestatementsAsync(entry.Id, [], CancellationToken.None);

        var row = await _fixture.Versions.GetVersionByIdAsync(version.Id, CancellationToken.None);
        await Assert.That(row!.Metadata).IsEqualTo("{}");
    }
}
