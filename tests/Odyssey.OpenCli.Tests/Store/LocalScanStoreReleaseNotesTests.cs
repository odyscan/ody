using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.Models;
using static Odyssey.OpenCli.Tests.Store.LocalScanStoreFixture;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class LocalScanStoreReleaseNotesTests : IDisposable
{
    private readonly LocalScanStoreFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_ReturnsOnlyEmptyNotesStoredInsideTheWindow()
    {
        var entry = await PersistVersionsAsync(
            ("1.0.0", "", EnrichmentKind.Unspecified),
            ("1.1.0", "notes", EnrichmentKind.ChangelogSection),
            ("1.2.0", "", EnrichmentKind.Unspecified));
        await SetCreatedAtAsync(entry.Id, "1.0.0", new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, new DateTime(2026, 9, 25, 0, 0, 0, DateTimeKind.Utc), KindBelow, includePrerelease: true, 20, CancellationToken.None);

        await Assert.That(awaiting.Keys).IsEquivalentTo(["1.2.0"]);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_OverTheLimit_ReturnsTheOldestRowsFirst()
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""), ("1.1.0", ""), ("1.2.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0", DateTime.UtcNow.AddMinutes(-1));
        await SetCreatedAtAsync(entry.Id, "1.1.0", DateTime.UtcNow.AddMinutes(-3));
        await SetCreatedAtAsync(entry.Id, "1.2.0", DateTime.UtcNow.AddMinutes(-2));

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: true, 2, CancellationToken.None);

        await Assert.That(awaiting.Keys).IsEquivalentTo(["1.1.0", "1.2.0"]);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_WithoutPrereleases_SkipsThemBeforeTheLimit()
    {
        var entry = await PersistVersionsAsync(("1.0.0-beta.1", ""), ("1.0.0-beta.2", ""), ("1.0.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0-beta.1", DateTime.UtcNow.AddMinutes(-3));
        await SetCreatedAtAsync(entry.Id, "1.0.0-beta.2", DateTime.UtcNow.AddMinutes(-2));
        await SetCreatedAtAsync(entry.Id, "1.0.0", DateTime.UtcNow.AddMinutes(-1));

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: false, 1, CancellationToken.None);

        await Assert.That(awaiting.Keys).IsEquivalentTo(["1.0.0"]);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_ARowStoredExactlyAtTheWindowEdge_IsOutside()
    {
        var edge = new DateTime(2026, 9, 25, 0, 0, 0, DateTimeKind.Utc);
        var entry = await PersistVersionsAsync(("1.0.0", ""), ("1.1.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0", edge);
        await SetCreatedAtAsync(entry.Id, "1.1.0", edge.AddSeconds(1));

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(entry.Id, edge, KindBelow, includePrerelease: true, 20, CancellationToken.None);

        await Assert.That(awaiting.Keys).IsEquivalentTo(["1.1.0"]);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_CalledAgain_ReachesTheRowsTheLastCallLeftOut()
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""), ("1.1.0", ""), ("1.2.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0", DateTime.UtcNow.AddMinutes(-3));
        await SetCreatedAtAsync(entry.Id, "1.1.0", DateTime.UtcNow.AddMinutes(-2));
        await SetCreatedAtAsync(entry.Id, "1.2.0", DateTime.UtcNow.AddMinutes(-1));
        var since = DateTime.UtcNow.AddDays(-7);

        var first = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(entry.Id, since, KindBelow, includePrerelease: true, 2, CancellationToken.None);
        var second = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(entry.Id, since, KindBelow, includePrerelease: true, 2, CancellationToken.None);

        await Assert.That(first.Keys).IsEquivalentTo(["1.0.0", "1.1.0"]);
        await Assert.That(second.Keys).Contains("1.2.0")
            .Because("the oldest rows can miss every time, and the rest must still get their turn before the window closes");
    }

    [Test]
    [Arguments(1, true, true)]
    [Arguments(30, true, true)]
    [Arguments(100, true, false)]
    [Arguments(1, false, false)]
    public async Task ClaimVersionsAwaitingNotesAsync_RowStored90DaysAgo_IsRetriedWhenSourcesWereFoundSince(
        int daysAgo, bool found, bool retried)
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0", DateTime.UtcNow.AddDays(-90));
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            found ? [new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, "https://api.github.com/repos/some/repo/releases", "", "", false)] : [],
            DateTime.UtcNow.AddDays(-daysAgo),
            CancellationToken.None);

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: true, 20, CancellationToken.None);

        await Assert.That(awaiting.Count).IsEqualTo(retried ? 1 : 0);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_OldRowsAfterNewSources_AreEachRetriedOnce()
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""), ("1.1.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0", DateTime.UtcNow.AddDays(-90));
        await SetCreatedAtAsync(entry.Id, "1.1.0", DateTime.UtcNow.AddDays(-80));
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, "https://api.github.com/repos/some/repo/releases", "", "", false)],
            DateTime.UtcNow.AddDays(-1),
            CancellationToken.None);

        List<string> claimed = [];
        for (var scan = 0; scan < 3; scan++)
        {
            claimed.AddRange((await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
                entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: true, 1, CancellationToken.None)).Keys);
        }

        await Assert.That(claimed).IsEquivalentTo(["1.0.0", "1.1.0"]);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_OldRowsAfterNewSources_ComeAfterRecentOnes()
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""), ("2.0.0", ""));
        await SetCreatedAtAsync(entry.Id, "1.0.0", DateTime.UtcNow.AddDays(-90));
        await SetCreatedAtAsync(entry.Id, "2.0.0", DateTime.UtcNow.AddDays(-2));
        await _fixture.LocalStore.SaveEnrichmentSourcesAsync(
            entry.Id,
            [new DiscoveredEnrichmentSource(ScanSourceType.GitHubReleases, "https://api.github.com/repos/some/repo/releases", "", "", false)],
            DateTime.UtcNow.AddDays(-1),
            CancellationToken.None);

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: true, 1, CancellationToken.None);

        await Assert.That(awaiting.Keys).IsEquivalentTo(["2.0.0"])
            .Because("a recent row's window closes, and an old row keeps its one retry until it is claimed");
    }

    [Test]
    public async Task ApplyRestatementsAsync_RecoveredNotes_FillOnlyNotesStillEmpty()
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""), ("1.1.0", "notes we already had"));
        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0", "1.1.0"], CancellationToken.None);

        await _fixture.ScanStore.ApplyRestatementsAsync(
            entry.Id,
            [
                new VersionRestatement(stored["1.0.0"].Id, []) { ReleaseNotes = "late notes" },
                new VersionRestatement(stored["1.1.0"].Id, []) { ReleaseNotes = "late notes" },
            ],
            CancellationToken.None);

        var after = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0", "1.1.0"], CancellationToken.None);
        await Assert.That(after["1.0.0"].ReleaseNotes).IsEqualTo("late notes");
        await Assert.That(after["1.1.0"].ReleaseNotes).IsEqualTo("notes we already had");
    }

    [Test]
    public async Task Persist_NotesAsLongAsHighcharts9_AreKeptWhole()
    {
        var notes = new string('n', 15_000);
        var entry = await PersistVersionsAsync(("9.1.0", notes));

        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["9.1.0"], CancellationToken.None);

        await Assert.That(stored["9.1.0"].ReleaseNotes).IsEqualTo(notes);
    }

    [Test]
    public async Task PersistAndRestate_ReleaseNotesLongerThanTheBound_AreStoredTruncated()
    {
        var oversized = new string('n', VersionBounds.MaxReleaseNotesLength + 500);
        var entry = await PersistVersionsAsync(("1.0.0", oversized), ("1.1.0", ""));
        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.1.0"], CancellationToken.None);

        await _fixture.ScanStore.ApplyRestatementsAsync(
            entry.Id,
            [new VersionRestatement(stored["1.1.0"].Id, []) { ReleaseNotes = oversized }],
            CancellationToken.None);

        var after = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0", "1.1.0"], CancellationToken.None);
        await Assert.That(after["1.0.0"].ReleaseNotes).IsEqualTo(oversized[..VersionBounds.MaxReleaseNotesLength]);
        await Assert.That(after["1.1.0"].ReleaseNotes).IsEqualTo(oversized[..VersionBounds.MaxReleaseNotesLength]);
    }

    private const EnrichmentKind KindBelow = EnrichmentKind.ChangelogSection;

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_AWeakRow_IsReturnedWithItsKind()
    {
        var entry = await PersistVersionsAsync(
            ("1.0.0", "", EnrichmentKind.Unspecified),
            ("1.1.0", "publisher boilerplate", EnrichmentKind.RegistryMetadata),
            ("1.2.0", "the release", EnrichmentKind.PublishedRelease));

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: true, 20, CancellationToken.None);

        await Assert.That(awaiting.Keys).IsEquivalentTo(["1.0.0", "1.1.0"]);
        await Assert.That(awaiting["1.0.0"].Kind).IsNull();
        await Assert.That(awaiting["1.1.0"].Kind).IsEqualTo(EnrichmentKind.RegistryMetadata);
    }

    [Test]
    public async Task ClaimVersionsAwaitingNotesAsync_ARow_IsReturnedWithItsReleaseDate()
    {
        var entry = await PersistVersionsAsync(("1.0.0", ""));

        var awaiting = await _fixture.ScanStore.ClaimVersionsAwaitingNotesAsync(
            entry.Id, DateTime.UtcNow.AddDays(-7), KindBelow, includePrerelease: true, 20, CancellationToken.None);

        await Assert.That(awaiting["1.0.0"].ReleasedAt).IsEqualTo(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    [Test]
    public async Task GetExistingVersionsAndGetVersionById_ReturnTheStoredNotesKind()
    {
        var entry = await PersistVersionsAsync(("1.0.0", "the release", EnrichmentKind.PublishedRelease));

        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0"], CancellationToken.None);
        var byId = await _fixture.ScanStore.GetVersionByIdAsync(stored["1.0.0"].Id, CancellationToken.None);

        await Assert.That(stored["1.0.0"].ReleaseNotesKind).IsEqualTo(EnrichmentKind.PublishedRelease);
        await Assert.That(byId!.ReleaseNotesKind).IsEqualTo(EnrichmentKind.PublishedRelease);
    }

    [Test]
    public async Task ApplyRestatementsAsync_RecoveredNotes_ReplaceOnlyStoredNotesOfALowerKind()
    {
        var entry = await PersistVersionsAsync(
            ("1.0.0", "publisher boilerplate", EnrichmentKind.RegistryMetadata),
            ("1.1.0", "the changelog entry", EnrichmentKind.ChangelogSection));
        var stored = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0", "1.1.0"], CancellationToken.None);

        await _fixture.ScanStore.ApplyRestatementsAsync(
            entry.Id,
            [
                new VersionRestatement(stored["1.0.0"].Id, [])
                {
                    ReleaseNotes = "a changelog entry", ReleaseNotesKind = EnrichmentKind.ChangelogSection,
                },
                new VersionRestatement(stored["1.1.0"].Id, [])
                {
                    ReleaseNotes = "another changelog", ReleaseNotesKind = EnrichmentKind.ChangelogSection,
                },
            ],
            CancellationToken.None);

        var notes = await _fixture.ScanStore.GetExistingVersionsAsync(entry.Id, ["1.0.0", "1.1.0"], CancellationToken.None);
        await Assert.That(notes["1.0.0"].ReleaseNotes).IsEqualTo("a changelog entry");
        await Assert.That(notes["1.0.0"].ReleaseNotesKind).IsEqualTo(EnrichmentKind.ChangelogSection);
        await Assert.That(notes["1.1.0"].ReleaseNotes).IsEqualTo("the changelog entry");
    }

    private Task<InventoryEntry> PersistVersionsAsync(params (string Version, string Notes)[] versions) =>
        PersistVersionsAsync([.. versions.Select(v => (v.Version, v.Notes, EnrichmentKind.Unspecified))]);

    private async Task<InventoryEntry> PersistVersionsAsync(
        params (string Version, string Notes, EnrichmentKind Kind)[] versions)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SaveAsync(NewEntry("npm", "lodash", "1.0.0"));
        await _fixture.ScanStore.LoadScanTargetAsync(entry.Id, CancellationToken.None);

        var releasedAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await _fixture.ScanStore.PersistVersionsAndTransitionsAsync(
            entry.Id,
            [
                .. versions.Select(v => new IntegrationVersion(Guid.CreateVersion7(), v.Version, releasedAt, v.Notes, null)
                {
                    ReleaseNotesKind = v.Kind,
                }),
            ],
            [],
            CancellationToken.None);
        return entry;
    }

    private async Task SetCreatedAtAsync(Guid integrationId, string version, DateTime createdAt)
    {
        await using var db = await _fixture.Connection.OpenAsync(CancellationToken.None);
        await using var update = db.CreateCommand();
        update.CommandText =
            "UPDATE integration_versions SET created_at = $at WHERE integration_id = $id AND version = $v;";
        update.Parameters.AddWithValue("$at", SqliteTimestamp.Format(createdAt));
        update.Parameters.AddWithValue("$id", integrationId.ToString("D"));
        update.Parameters.AddWithValue("$v", version);
        await Assert.That(await update.ExecuteNonQueryAsync()).IsEqualTo(1);
    }
}
