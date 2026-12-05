using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Advisories;

public sealed class PersistedAdvisoryProviderTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly OdysseyWorkspace _workspace;

    public PersistedAdvisoryProviderTests()
    {
        _temp = TempWorkspace.Create("odyssey-tests");
        _workspace = _temp.Workspace;
        _workspace.EnsureCreated();
    }

    public void Dispose() => _temp.Dispose();

    private AdvisoryStore CreateStore() => new(new SqliteWorkspaceConnection(_workspace, NullLogger.Instance));

    [Test]
    public async Task NonOsvEcosystem_ReturnsCleanWithoutStoreRow()
    {
        var store = CreateStore();
        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);

        var lookup = await provider.GetAdvisoriesAsync("rest-api", "api.stripe.com", "2024-01-01", null, CancellationToken.None);

        await Assert.That(lookup.Checked).IsTrue()
            .Because("rest-api is not OSV-indexed, so there is nothing to check, which is clean, not unchecked");
        await Assert.That(lookup.Advisories).IsEmpty();
    }

    [Test]
    public async Task OsvEcosystem_NeverChecked_ReturnsUnavailable()
    {
        var store = CreateStore();
        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);

        var lookup = await provider.GetAdvisoriesAsync("npm", "lodash", "4.17.20", null, CancellationToken.None);

        await Assert.That(lookup.Checked).IsFalse().Because("no pass stored a row, which must never read as clean");
    }

    [Test]
    public async Task CheckedClean_ReturnsClean()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync([new AdvisorySetRecord("npm", "left-pad", "1.3.0", [])], DateTime.UtcNow, CancellationToken.None);
        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);

        var lookup = await provider.GetAdvisoriesAsync("npm", "left-pad", "1.3.0", null, CancellationToken.None);

        await Assert.That(lookup.Checked).IsTrue();
        await Assert.That(lookup.Advisories).IsEmpty();
    }

    [Test]
    public async Task Vulnerable_ReturnsFoundWithStoredAdvisories()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new SecurityAdvisory("GHSA-aaaa", "9.8", null, "Prototype pollution", "4.17.21", "https://osv.dev/vulnerability/GHSA-aaaa")])],
            DateTime.UtcNow, CancellationToken.None);
        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);

        var lookup = await provider.GetAdvisoriesAsync("npm", "lodash", "4.17.20", null, CancellationToken.None);

        await Assert.That(lookup.Checked).IsTrue();
        await Assert.That(lookup.Advisories.Count).IsEqualTo(1);
        await Assert.That(lookup.Advisories[0].Id).IsEqualTo("GHSA-aaaa");
    }

    [Test]
    public async Task StaleRow_NotRefreshedByLatestPass_ReturnsUnavailable()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new SecurityAdvisory("GHSA-withdrawn", "9.8", null, "since withdrawn", "4.17.21", "u")])],
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);
        await store.UpsertSetsAsync([], new DateTime(2026, 7, 5, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);
        var lookup = await provider.GetAdvisoriesAsync("npm", "lodash", "4.17.20", null, CancellationToken.None);

        await Assert.That(lookup.Checked).IsFalse()
            .Because("a later pass with an empty set, as in an OSV outage, moved the horizon past the row");
        await Assert.That(lookup.Advisories).IsEmpty();
    }

    [Test]
    public async Task FreshlyRefreshedRow_ByLatestPass_ReturnsFound()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20", [])],
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new SecurityAdvisory("GHSA-fresh", "9.8", null, "current", "4.17.21", "u")])],
            new DateTime(2026, 7, 5, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);
        var lookup = await provider.GetAdvisoriesAsync("npm", "lodash", "4.17.20", null, CancellationToken.None);

        await Assert.That(lookup.Checked).IsTrue();
        await Assert.That(lookup.Advisories.Count).IsEqualTo(1);
        await Assert.That(lookup.Advisories[0].Id).IsEqualTo("GHSA-fresh");
    }

    [Test]
    public async Task StoredScoreOutsideTheCvssRange_DropsTheScoreAndKeepsTheBand()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new SecurityAdvisory("GHSA-oob", "Critical", 99.9, "Impossible score", "", "u")])],
            DateTime.UtcNow, CancellationToken.None);
        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);

        var lookup = await provider.GetAdvisoriesAsync("npm", "lodash", "4.17.20", null, CancellationToken.None);

        await Assert.That(lookup.Advisories[0].CvssScore).IsNull()
            .Because("a row stored before the CVSS bound existed holds whatever the feed sent, so the bound applies on read too");
        await Assert.That(lookup.Advisories[0].Severity).IsEqualTo("Critical");
    }

    [Test]
    public async Task StoredScoreOnTheRangeCeiling_IsKeptWhole()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new SecurityAdvisory("GHSA-ten", "Critical", 10.0, "Maximum score", "", "u")])],
            DateTime.UtcNow, CancellationToken.None);
        var provider = new PersistedAdvisoryProvider(store, BuiltInEcosystems.Facts, NullLogger<PersistedAdvisoryProvider>.Instance);

        var lookup = await provider.GetAdvisoriesAsync("npm", "lodash", "4.17.20", null, CancellationToken.None);

        await Assert.That(lookup.Advisories[0].CvssScore).IsEqualTo(10.0)
            .Because("without the ceiling case, the rejection test could not tell 'past 10' from 'every score'");
    }
}
