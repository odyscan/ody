using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.Models;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class LocalScanStoreVersionTests : IDisposable
{
    private readonly LocalScanStoreFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task GetOrCreateVersionIdAsync_NoExistingVersion_CreatesAndReturnsId()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));

        var id = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, "8.4.0", CancellationToken.None);

        await Assert.That(id).IsNotEqualTo(Guid.Empty);

        var version = await _fixture.ScanStore.GetVersionByIdAsync(id, CancellationToken.None);
        await Assert.That(version).IsNotNull();
        await Assert.That(version!.Version).IsEqualTo("8.4.0");
    }

    [Test]
    public async Task GetOrCreateVersionIdAsync_NoExistingVersion_StoresNoReleaseDate()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));

        var id = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, "8.4.0", CancellationToken.None);

        var version = await _fixture.ScanStore.GetVersionByIdAsync(id, CancellationToken.None);
        await Assert.That(version!.ReleasedAt).IsNull();
    }

    [Test]
    public async Task PersistVersions_NoReleaseDate_ReadsBackAsNone()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id, [new IntegrationVersion(Guid.NewGuid(), "1.0.0", null, "", null)], [], CancellationToken.None);

        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0"], CancellationToken.None);
        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), EnrichmentKind.ChangelogSection, 20, CancellationToken.None);
        await Assert.That(stored["1.0.0"].ReleasedAt).IsNull();
        await Assert.That(awaiting["1.0.0"].ReleasedAt).IsNull();
    }

    [Test]
    public async Task PersistVersions_SameVersionWithNoReleaseDate_KeepsTheStoredDate()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);
        await PersistVersionAsync(entry.Id, "1.0.0");

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id, [new IntegrationVersion(Guid.NewGuid(), "1.0.0", null, "", null)], [], CancellationToken.None);

        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0"], CancellationToken.None);
        await Assert.That(stored["1.0.0"].ReleasedAt)
            .IsEqualTo(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    [Test]
    public async Task GetOrCreateVersionIdAsync_ExistingVersion_ReturnsSameId()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));

        var first = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, "8.4.0", CancellationToken.None);
        var second = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, "8.4.0", CancellationToken.None);

        await Assert.That(second).IsEqualTo(first);
    }

    [Test]
    public async Task GetOrCreateVersionIdAsync_NullOrEmptyVersion_ReturnsStableSentinel()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", string.Empty));

        var first = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, null, CancellationToken.None);
        var second = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, null, CancellationToken.None);

        await Assert.That(first).IsEqualTo(second)
            .Because("a manifest with no stated version still needs a stable id to deduplicate its first transition");
        await Assert.That(first).IsNotEqualTo(Guid.Empty);
    }

    [Test]
    public async Task GetVersionStringsAsync_ReturnsEveryVersionTheIntegrationHolds()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var versions = new[] { "1.0.0", "1.1.0", "2.0.0" }
            .Select(v => new IntegrationVersion(Guid.NewGuid(), v, releasedAt, "notes", null))
            .ToList();

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(entry.Id, versions, [], CancellationToken.None);

        var held = await _fixture.ScanStore.GetVersionStringsAsync(entry.Id, CancellationToken.None);

        await Assert.That(held).IsEquivalentTo(["1.0.0", "1.1.0", "2.0.0"]);
    }

    [Test]
    public async Task GetVersionStringsAsync_DoesNotReturnAnotherIntegrationsVersions()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var mine = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        var theirs = await _fixture.SaveAsync(NewEntry("npm", "express", "1.0.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(mine.Id, CancellationToken.None);

        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            mine.Id, [new IntegrationVersion(Guid.NewGuid(), "1.0.0", releasedAt, "notes", null)],
            [], CancellationToken.None);
        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            theirs.Id, [new IntegrationVersion(Guid.NewGuid(), "9.9.9", releasedAt, "notes", null)],
            [], CancellationToken.None);

        var held = await _fixture.ScanStore.GetVersionStringsAsync(mine.Id, CancellationToken.None);

        await Assert.That(held).IsEquivalentTo(["1.0.0"])
            .Because("every package has a 1.0.0, so a leak would report another package's versions as this one's");
    }

    [Test]
    public async Task GetVersionMetadataAsync_BaselineInAnotherCase_ReadsTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "1.0.0-rc.1"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);
        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [new IntegrationVersion(Guid.NewGuid(), "1.0.0-RC.1", releasedAt, "notes", """{"nuget":{"licenseExpression":"MIT"}}""")],
            [],
            CancellationToken.None);

        var bag = await _fixture.Versions.GetMetadataIgnoringCaseAsync(entry.Id, "1.0.0-rc.1", CancellationToken.None);

        await Assert.That(bag?["nuget"]?["licenseExpression"]?.GetValue<string>()).IsEqualTo("MIT")
            .Because("a report's baseline is the version the workspace runs, which may differ in case from the registry's");
    }

    [Test]
    public async Task GetVersionMetadataAsync_BothSpellingsHeld_ReadsTheExactOne()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "1.0.0-rc.1"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);
        var releasedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [
                new IntegrationVersion(Guid.NewGuid(), "1.0.0-RC.1", releasedAt, "notes", """{"nuget":{"licenseExpression":"MIT"}}"""),
                new IntegrationVersion(Guid.NewGuid(), "1.0.0-rc.1", releasedAt, "notes", """{"nuget":{"licenseExpression":"ISC"}}"""),
            ],
            [],
            CancellationToken.None);

        var bag = await _fixture.Versions.GetMetadataIgnoringCaseAsync(entry.Id, "1.0.0-rc.1", CancellationToken.None);

        await Assert.That(bag?["nuget"]?["licenseExpression"]?.GetValue<string>()).IsEqualTo("ISC");
    }

    [Test]
    public async Task GetExistingVersionsAsync_MultipleKeys_ResolveEachToItsOwnRow()
    {
        var persisted = await PersistTwoVersionsWithTransitionsAsync();

        var versions = await _fixture.ScanStore.GetExistingVersionsAsync(
            persisted.IntegrationId, ["8.5.0", "8.6.0", "9.0.0"], CancellationToken.None);

        await Assert.That(versions.Count).IsEqualTo(2)
            .Because("9.0.0 is unknown, so a mis-bound parameter cannot pass by returning every row");
        await Assert.That(versions["8.5.0"].Id).IsEqualTo(persisted.Minor.Id)
            .Because("a one-key query cannot catch keys bound to the wrong IN-list parameter");
        await Assert.That(versions["8.5.0"].ReleaseNotes).IsEqualTo("notes for 8.5.0");
        await Assert.That(versions["8.6.0"].Id).IsEqualTo(persisted.Patch.Id);
        await Assert.That(versions["8.6.0"].ReleaseNotes).IsEqualTo("notes for 8.6.0");
    }

    [Test]
    public async Task GetExistingTransitionsAsync_MultipleKeys_ResolveEachToItsOwnRow()
    {
        var persisted = await PersistTwoVersionsWithTransitionsAsync();

        var transitions = await _fixture.ScanStore.GetExistingTransitionsAsync(
            persisted.IntegrationId,
            new HashSet<Guid> { persisted.Minor.Id, persisted.Patch.Id },
            CancellationToken.None);

        await Assert.That(transitions.Count).IsEqualTo(2);
        await Assert.That(transitions.Single(t => t.ToVersionId == persisted.Minor.Id).FromVersionId)
            .IsEqualTo(persisted.BaseVersionId);
        await Assert.That(transitions.Single(t => t.ToVersionId == persisted.Patch.Id).FromVersionId)
            .IsEqualTo(persisted.Minor.Id);
    }

    private sealed record TwoVersionChain(Guid IntegrationId, Guid BaseVersionId, IntegrationVersion Minor, IntegrationVersion Patch);

    /// <summary>Persists 8.4.0 -> 8.5.0 -> 8.6.0, the arrange both multi-key getter tests need.</summary>
    private async Task<TwoVersionChain> PersistTwoVersionsWithTransitionsAsync()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.4.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var baseVersionId = await _fixture.ScanStore.GetOrCreateVersionIdAsync(entry.Id, "8.4.0", CancellationToken.None);
        var minor = new IntegrationVersion(
            Guid.NewGuid(), "8.5.0", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), "notes for 8.5.0", null);
        var patch = new IntegrationVersion(
            Guid.NewGuid(), "8.6.0", new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc), "notes for 8.6.0", null);

        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [minor, patch],
            [
                new VersionTransition
                {
                    Id = Guid.NewGuid(),
                    FromVersionId = baseVersionId,
                    ToVersionId = minor.Id,
                    HasBreakingChanges = false,
                },
                new VersionTransition
                {
                    Id = Guid.NewGuid(),
                    FromVersionId = minor.Id,
                    ToVersionId = patch.Id,
                    HasBreakingChanges = true,
                },
            ],
            CancellationToken.None);

        return new TwoVersionChain(entry.Id, baseVersionId, minor, patch);
    }

    [Test]
    public async Task GetExistingVersionsAsync_WithoutInitializeAsync_AnswersFromAFreshDatabase()
    {
        var existing = await _fixture.ScanStore.GetExistingVersionsAsync(Guid.NewGuid(), ["1.0.0"], CancellationToken.None);

        await Assert.That(existing).IsEmpty();
    }

    [Test]
    public async Task DeleteIntegration_CascadesToVersionRows()
    {
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Serilog", "3.1.0"));
        await PersistVersionAsync(entry.Id, "3.1.0");
        await Assert.That(await _fixture.ScanStore.GetVersionStringsAsync(entry.Id, CancellationToken.None)).Count().IsEqualTo(1);

        await _fixture.Temp.ExecuteAsync($"DELETE FROM integrations WHERE id = '{entry.Id:D}';");

        await Assert.That(await _fixture.ScanStore.GetVersionStringsAsync(entry.Id, CancellationToken.None)).IsEmpty()
            .Because("ON DELETE CASCADE fires; the delete is raw SQL because ILocalStore has no single delete");
    }

    [Test]
    public async Task GetOrCreateVersionIdAsync_AfterRediscovery_TheStoredIdSatisfiesTheForeignKey()
    {
        var first = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.0.0"));
        var stored = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.1.0"));
        await Assert.That(stored.Id).IsEqualTo(first.Id)
            .Because("rediscovery upserts a fresh Guid, but the row keeps the first id");

        await _fixture.ScanStore.GetOrCreateVersionIdAsync(stored.Id, "8.1.0", CancellationToken.None);

        await Assert.That(await _fixture.ScanStore.GetVersionStringsAsync(stored.Id, CancellationToken.None))
            .IsEquivalentTo(["8.1.0"]);
    }

    [Test]
    public async Task SchemaBump_DropsTheKnownVersionSet()
    {
        var entry = await _fixture.SaveAsync(NewEntry("nuget", "Polly", "8.0.0"));
        await PersistVersionAsync(entry.Id, "8.0.0");

        await _fixture.Temp.LowerSchemaVersionAsync();
        await new SqliteLocalStore(new SqliteWorkspaceConnection(_fixture.Workspace, NullLogger.Instance)).InitializeAsync(CancellationToken.None);

        await Assert.That(await _fixture.ScanStore.GetVersionStringsAsync(entry.Id, CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task GetOrCreateVersionIdAsync_BlankVersionOnTheVersionStore_Throws()
    {
        await Assert.That(() => _fixture.Versions.GetOrCreateVersionIdAsync(Guid.NewGuid(), " ", CancellationToken.None))
            .Throws<ArgumentException>()
            .Because("the sentinel for \"no version\" is LocalScanStore's; the version store never writes a blank row");
    }

    private Task PersistVersionAsync(Guid integrationId, string version) =>
        _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            integrationId,
            [new IntegrationVersion(Guid.NewGuid(), version, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), string.Empty, null)],
            [],
            CancellationToken.None);
}
