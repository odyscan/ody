using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.OpenCli.Tests.Advisories.Fakes;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Advisories;

public sealed class AdvisoryScanPassTests : IDisposable
{
    /// <summary>The pass reads only the gate's rule and OSV names, never its stored lookups.</summary>
    private static readonly OsvAdvisoryGate CleanGate =
        new(Reporting.FakeSecurityAdvisoryProvider.Clean, BuiltInEcosystems.Facts);

    private readonly TempWorkspace _temp;
    private readonly OdysseyWorkspace _workspace;

    public AdvisoryScanPassTests()
    {
        _temp = TempWorkspace.Create("odyssey-tests");
        _workspace = _temp.Workspace;
        _workspace.EnsureCreated();
    }

    public void Dispose() => _temp.Dispose();

    private AdvisoryStore CreateStore() => new(new SqliteWorkspaceConnection(_workspace, NullLogger.Instance));

    private static InventoryEntry Entry(string ecosystem, string identifier, string? version, string feedUrl) =>
        new()
        {
            Ecosystem = ecosystem,
            Identifier = identifier,
            ResolvedVersion = version,
            ResolvedFeedUrl = feedUrl,
            DiscoveredAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

    [Test]
    public async Task RunAsync_PersistsFoundAndCleanResults()
    {
        var store = CreateStore();
        var found = AdvisoryLookup.Found([new SecurityAdvisory("GHSA-x", "9.8", null, "bad", "1.0.1", "u")]);
        var client = new StubOsvAdvisoryClient([found, AdvisoryLookup.Clean]);
        var pass = new AdvisoryScanPass(client, store, CleanGate, NullLogger<AdvisoryScanPass>.Instance);

        var integrations = new[]
        {
            Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org"),
            Entry("nuget", "Newtonsoft.Json", "13.0.3", "https://api.nuget.org/v3/index.json"),
        };

        await pass.RunAsync(integrations, [], DateTime.UtcNow, CancellationToken.None);

        var lodash = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);
        var newtonsoft = await store.GetSetAsync("nuget", "Newtonsoft.Json", "13.0.3", CancellationToken.None);
        await Assert.That(lodash!.Advisories.Count).IsEqualTo(1);
        await Assert.That(newtonsoft!.Advisories).IsEmpty();
        await Assert.That(client.LastQueries![1].OsvEcosystem).IsEqualTo("NuGet")
            .Because("the store key uses the Odyssey ecosystem, while the OSV query uses the OSV name");
    }

    [Test]
    public async Task RunAsync_ChecksPublicTransitivePackagesBesideIntegrations()
    {
        var store = CreateStore();
        var found = AdvisoryLookup.Found([new SecurityAdvisory("GHSA-m", "CRITICAL", null, "proto", "1.2.6", "u")]);
        var client = new StubOsvAdvisoryClient([AdvisoryLookup.Clean, found]);
        var pass = new AdvisoryScanPass(client, store, CleanGate, NullLogger<AdvisoryScanPass>.Instance);

        await pass.RunAsync(
            [Entry("npm", "lodash", "4.17.21", "https://registry.npmjs.org")],
            [
                new TransitivePackageRecord("npm", "minimist", "1.2.5", ["package-lock.json"], "https://registry.npmjs.org/"),
                new TransitivePackageRecord("npm", "@acme/internal", "2.0.0", ["package-lock.json"], "https://npm.acme.internal/"),
            ],
            DateTime.UtcNow,
            CancellationToken.None);

        await Assert.That(client.LastQueries!.Select(q => q.Identifier)).IsEquivalentTo(["lodash", "minimist"])
            .Because("one batch covers both, and a transitive pair on a private feed is never sent");
        var minimist = await store.GetSetAsync("npm", "minimist", "1.2.5", CancellationToken.None);
        await Assert.That(minimist!.Advisories.Single().Id).IsEqualTo("GHSA-m");
    }

    [Test]
    public async Task RunAsync_SkipsPrivateFeedAndRestApiAndVersionless()
    {
        var store = CreateStore();
        var client = new StubOsvAdvisoryClient([AdvisoryLookup.Clean]);
        var pass = new AdvisoryScanPass(client, store, CleanGate, NullLogger<AdvisoryScanPass>.Instance);

        var integrations = new[]
        {
            Entry("npm", "private-pkg", "1.0.0", "https://npm.mycorp.internal"),
            Entry("rest-api", "api.stripe.com", "2024-01-01", ""),
            Entry("npm", "no-version", null, "https://registry.npmjs.org"),
            Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org"),
        };

        await pass.RunAsync(integrations, [], DateTime.UtcNow, CancellationToken.None);

        await Assert.That(client.LastQueries!.Count).IsEqualTo(1);
        await Assert.That(client.LastQueries![0].Identifier).IsEqualTo("lodash");
        await Assert.That(await store.GetSetAsync("npm", "private-pkg", "1.0.0", CancellationToken.None)).IsNull();
    }

    [Test]
    public async Task RunAsync_LeavesPriorRowWhenLookupUnavailable()
    {
        var store = CreateStore();
        await store.UpsertSetsAsync(
            [new AdvisorySetRecord("npm", "lodash", "4.17.20",
                [new SecurityAdvisory("GHSA-known", "9.8", null, "known", "4.17.21", "u")])],
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);

        var client = new StubOsvAdvisoryClient([AdvisoryLookup.Unavailable]);
        var pass = new AdvisoryScanPass(client, store, CleanGate, NullLogger<AdvisoryScanPass>.Instance);

        await pass.RunAsync(
            [Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org")],
            [], DateTime.UtcNow, CancellationToken.None);

        var set = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);
        await Assert.That(set!.Advisories.Count).IsEqualTo(1);
        await Assert.That(set.Advisories[0].Id).IsEqualTo("GHSA-known");
    }

    [Test]
    public async Task RunAsync_WhenStoreWriteThrows_LogsWarningAndDoesNotAbortScan()
    {
        var logger = new CapturingLogger<AdvisoryScanPass>();
        var client = new StubOsvAdvisoryClient([AdvisoryLookup.Clean]);
        using var unwritable = TempWorkspace.Create("odyssey-tests");
        await File.WriteAllTextAsync(unwritable.Workspace.WorkspaceDirectory, string.Empty);
        var pass = new AdvisoryScanPass(
            client, new AdvisoryStore(new SqliteWorkspaceConnection(unwritable.Workspace, NullLogger.Instance)), CleanGate,
            logger);

        await pass.RunAsync(
            [Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org")],
            [], DateTime.UtcNow, CancellationToken.None);

        var warning = logger.Entries.Single(e => e.Level == LogLevel.Warning);
        await Assert.That(warning.Exception).IsTypeOf<IOException>()
            .Because(".ody is a file, so the advisory write fails with an IOException, as a full disk would");
    }

    [Test]
    public async Task RunAsync_FewerResultsThanQueries_PersistsNothing()
    {
        var store = CreateStore();
        var integrations = new[]
        {
            Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org"),
            Entry("nuget", "Newtonsoft.Json", "13.0.3", "https://api.nuget.org/v3/index.json"),
        };

        var client = new StubOsvAdvisoryClient([
            AdvisoryLookup.Found([new SecurityAdvisory("GHSA-x", "9.8", null, "bad", "1.0.1", "u")])
        ]);
        var pass = new AdvisoryScanPass(client, store, CleanGate, NullLogger<AdvisoryScanPass>.Instance);

        await pass.RunAsync(integrations, [], DateTime.UtcNow, CancellationToken.None);

        var lodash = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);
        var newtonsoft = await store.GetSetAsync("nuget", "Newtonsoft.Json", "13.0.3", CancellationToken.None);
        await Assert.That(lodash).IsNull()
            .Because("a short answer cannot be paired with the queries, even where it seems to cover one, and a "
                + "wrong pairing names the wrong package as vulnerable");
        await Assert.That(newtonsoft).IsNull();
    }

    [Test]
    public async Task RunAsync_FewerResultsThanQueries_StillAdvancesHorizon()
    {
        var store = CreateStore();
        var lodash = Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org");
        var newtonsoft = Entry("nuget", "Newtonsoft.Json", "13.0.3", "https://api.nuget.org/v3/index.json");

        var firstPass = new AdvisoryScanPass(
            new StubOsvAdvisoryClient([AdvisoryLookup.Clean, AdvisoryLookup.Clean]),
            store,
            CleanGate,
            NullLogger<AdvisoryScanPass>.Instance);
        await firstPass.RunAsync([lodash, newtonsoft], [], DateTime.UtcNow.AddHours(-1), CancellationToken.None);

        var beforeSecondPass = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);
        await Assert.That(beforeSecondPass!.Stale).IsFalse();

        var secondPass = new AdvisoryScanPass(
            new StubOsvAdvisoryClient([AdvisoryLookup.Clean]),
            store,
            CleanGate,
            NullLogger<AdvisoryScanPass>.Instance);
        await secondPass.RunAsync([lodash, newtonsoft], [], DateTime.UtcNow, CancellationToken.None);

        var afterSecondPass = await store.GetSetAsync("npm", "lodash", "4.17.20", CancellationToken.None);
        await Assert.That(afterSecondPass!.CheckedAt).IsEqualTo(beforeSecondPass.CheckedAt);
        await Assert.That(afterSecondPass.Stale).IsTrue()
            .Because("as in an OSV outage, the horizon moves, so prior rows read back as stale");
    }

    [Test]
    public async Task RunAsync_FewerResultsThanQueries_LogsError()
    {
        var store = CreateStore();
        var logger = new CapturingLogger<AdvisoryScanPass>();
        var client = new StubOsvAdvisoryClient([AdvisoryLookup.Clean]);
        var pass = new AdvisoryScanPass(client, store, CleanGate, logger);

        await pass.RunAsync(
            [
                Entry("npm", "lodash", "4.17.20", "https://registry.npmjs.org"),
                Entry("nuget", "Newtonsoft.Json", "13.0.3", "https://api.nuget.org/v3/index.json"),
            ],
            [], DateTime.UtcNow, CancellationToken.None);

        await Assert.That(logger.Messages(LogLevel.Error)).IsNotEmpty()
            .Because("an error, not a warning: a silently degraded vulnerability signal is what this guard makes loud");
    }

}
