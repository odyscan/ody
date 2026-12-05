using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class AdvisoryStoreTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-tests");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task GetSetAsync_WhenNeverChecked_ReturnsNull()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);

        await Assert.That(set).IsNull()
            .Because("no row means never checked, unlike a clean check, which stores an empty list");
    }

    [Test]
    public async Task UpsertSetsAsync_RoundTripsAdvisories()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        var checkedAt = new DateTime(2026, 7, 3, 10, 0, 0, DateTimeKind.Utc);
        var advisory = new Abstractions.Advisories.SecurityAdvisory(
            "GHSA-aaaa", "9.8", null, "Prototype pollution", "4.17.21", "https://osv.dev/vulnerability/GHSA-aaaa");

        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20", [advisory])], checkedAt, CancellationToken.None);
        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);

        await Assert.That(set).IsNotNull();
        await Assert.That(set!.CheckedAt).IsEqualTo(checkedAt);
        await Assert.That(set.Advisories.Count).IsEqualTo(1);
        await Assert.That(set.Advisories[0].Id).IsEqualTo("GHSA-aaaa");
        await Assert.That(set.Advisories[0].Severity).IsEqualTo("9.8");
        await Assert.That(set.Advisories[0].FixedVersion).IsEqualTo("4.17.21");
    }

    [Test]
    public async Task UpsertSetsAsync_CheckedClean_StoresEmptySetDistinctFromNull()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "left-pad", "1.3.0", [])],
            new DateTime(2026, 7, 3, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);
        var set = await store.GetSetAsync("npm", "left-pad", "1.3.0", CancellationToken.None);

        await Assert.That(set).IsNotNull();
        await Assert.That(set!.Advisories).IsEmpty();
    }

    [Test]
    public async Task UpsertSetsAsync_Overwrites_OnRepeatForSameVersion()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new Abstractions.Advisories.SecurityAdvisory("GHSA-old", "5.0", null, "old", "", "u")])],
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new Abstractions.Advisories.SecurityAdvisory("GHSA-old", "5.0", null, "old", "", "u"),
                 new Abstractions.Advisories.SecurityAdvisory("GHSA-new", "7.0", null, "new", "", "u")])],
            new DateTime(2026, 7, 2, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);

        await Assert.That(set!.Advisories.Count).IsEqualTo(2);
    }

    [Test]
    public async Task UpsertSetsAsync_PersistsEveryKeyInOnePass()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        var checkedAt = new DateTime(2026, 7, 4, 9, 0, 0, DateTimeKind.Utc);
        await store.UpsertSetsAsync(
            new[]
            {
                new AdvisorySetRecord("npm", "lodash", "4.17.20",
                    [new Abstractions.Advisories.SecurityAdvisory("GHSA-x", "9.8", null, "bad", "4.17.21", "u")]),
                new AdvisorySetRecord("nuget", "Newtonsoft.Json", "13.0.3", []),
            },
            checkedAt, CancellationToken.None);

        var lodash = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);
        var newtonsoft = await store.GetSetAsync("nuget", "Newtonsoft.Json", "13.0.3", CancellationToken.None);

        await Assert.That(lodash!.Advisories.Count).IsEqualTo(1);
        await Assert.That(lodash.CheckedAt).IsEqualTo(checkedAt);
        await Assert.That(newtonsoft).IsNotNull();
        await Assert.That(newtonsoft!.Advisories).IsEmpty();
    }

    [Test]
    public async Task UpsertSetsAsync_EmptyList_WritesNoRow()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.UpsertSetsAsync([], DateTime.UtcNow, CancellationToken.None);

        await Assert.That(await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None)).IsNull()
            .Because("an empty set, as in a total outage, moves the pass marker but writes no advisory row");
    }

    [Test]
    public async Task GetSetAsync_RowNotRefreshedByLaterPass_IsStale()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new Abstractions.Advisories.SecurityAdvisory("GHSA-x", "9.8", null, "bad", "4.17.21", "u")])],
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);
        await store.UpsertSetsAsync([], new DateTime(2026, 7, 5, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);

        await Assert.That(set!.Advisories.Count).IsEqualTo(1);
        await Assert.That(set.Stale).IsTrue()
            .Because("a later pass with an empty set, as in a total outage, does not refresh the row");
    }

    [Test]
    public async Task GetSetAsync_RowRefreshedByLatestPass_IsNotStale()
    {
        var store = new AdvisoryStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));

        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20", [])],
            new DateTime(2026, 7, 5, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);

        await Assert.That(set!.Stale).IsFalse();
    }
}
