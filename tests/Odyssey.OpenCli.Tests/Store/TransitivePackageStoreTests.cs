using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;
using TUnit.Assertions.Enums;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class TransitivePackageStoreTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly TransitivePackageStore _store;

    public TransitivePackageStoreTests()
    {
        _temp = TempWorkspace.Create("odyssey-transitive");
        _store = new TransitivePackageStore(new SqliteWorkspaceConnection(_temp.Workspace, NullLogger.Instance));
    }

    public void Dispose() => _temp.Dispose();

    private static TransitivePackageRecord Package(string ecosystem, string identifier, string version = "1.0.0") =>
        new(ecosystem, identifier, version, ["b/package-lock.json", "a/package-lock.json"], "https://registry.npmjs.org/");

    [Test]
    public async Task Replace_ThenList_RoundTripsEveryField()
    {
        var package = Package("npm", "minimist", "1.2.5");

        await _store.ReplaceAsync(DiscoveryFilter.None, [package], ["npm"], [], CancellationToken.None);

        var read = (await _store.ListAsync(CancellationToken.None)).Single();
        await Assert.That(read with { LockFiles = package.LockFiles }).IsEqualTo(package);
        await Assert.That(read.LockFiles).IsEquivalentTo(package.LockFiles, CollectionOrdering.Matching);
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task Replace_DropsWhatTheNewRunNoLongerResolves()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "minimist", "1.2.5")], ["npm", "nuget"], [], CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "minimist", "1.2.8")], ["npm"], [], CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Version)).IsEquivalentTo(["1.2.8"]);
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task Replace_KeepsTheRowsOfAnEcosystemWhoseLockFileFailed()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [Package("npm", "minimist"), Package("nuget", "System.Text.Json")],
            ["npm", "nuget"],
            [],
            CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "debug")], [], ["npm"], CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["debug", "minimist"])
            .Because("a lock that failed to parse is no evidence its packages went away");
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task Replace_EcosystemScoped_ReplacesOnlyThatEcosystemIgnoringCase()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [Package("npm", "minimist"), Package("nuget", "System.Text.Json")],
            ["npm", "nuget"],
            [],
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["NPM"], null), [Package("npm", "debug")], [], [], CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["debug", "System.Text.Json"]);
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["nuget"]);
    }

    [Test]
    public async Task Replace_Scoped_LeavesEverythingOutsideTheScope()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [Package("npm", "minimist"), Package("npm", "debug"), Package("nuget", "System.Text.Json")],
            ["npm", "nuget"],
            [],
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["npm"], "mini*"), [], [], [], CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["debug", "System.Text.Json"])
            .Because("a scoped discover saw only its own slice, so it says nothing about the rest");
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["nuget"]);
    }

    [Test]
    public async Task Replace_SeveralPatterns_ReplacesWhatAnyPatternMatches()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [Package("npm", "minimist"), Package("npm", "debug"), Package("npm", "chalk")],
            ["npm"],
            [],
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["npm"], "mini*", "DEBUG"), [], [], [], CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["chalk"]);
    }
}
