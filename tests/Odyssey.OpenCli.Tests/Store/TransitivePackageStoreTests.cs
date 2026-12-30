using Odyssey.Abstractions.Discovery;
using Odyssey.NuGet;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common.Orchestration;
using TUnit.Assertions.Enums;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class TransitivePackageStoreTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly TransitivePackageStore _store;

    public TransitivePackageStoreTests()
    {
        _temp = TempWorkspace.Create("odyssey-transitive");
        _store = new TransitivePackageStore(new SqliteWorkspaceConnection(_temp.Workspace), BuiltInEcosystems.Facts);
    }

    public void Dispose() => _temp.Dispose();

    private static TransitivePackageRecord Package(string ecosystem, string identifier, string version = "1.0.0") =>
        new(ecosystem, identifier, version, ["b/package-lock.json", "a/package-lock.json"], "https://registry.npmjs.org/");

    [Test]
    public async Task Replace_ThenList_RoundTripsEveryField()
    {
        var package = Package("npm", "minimist", "1.2.5");

        await _store.ReplaceAsync(DiscoveryFilter.None, [package], ["npm"], UnreadSources.None, CancellationToken.None);

        var read = (await _store.ListAsync(CancellationToken.None)).Single();
        await Assert.That(read with { Files = package.Files }).IsEqualTo(package);
        await Assert.That(read.Files).IsEquivalentTo(package.Files, CollectionOrdering.Matching);
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task Replace_DropsWhatTheNewRunNoLongerResolves()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "minimist", "1.2.5")], ["npm", "nuget"], UnreadSources.None, CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "minimist", "1.2.8")], ["npm"], UnreadSources.None, CancellationToken.None);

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
            UnreadSources.None,
            CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "debug")], [], new UnreadSources(["npm"], []), CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["debug", "minimist"])
            .Because("a lock that failed to parse is no evidence its packages went away");
        await Assert.That(await _store.ListLockedEcosystemsAsync(CancellationToken.None)).IsEquivalentTo(["npm"]);
    }

    [Test]
    public async Task Replace_KeepsOnlyTheRowsAFailedManifestDeclared()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [
                Package("nuget", "Newtonsoft.Json", "12.0.3") with { Files = ["b/b.csproj"] },
                Package("nuget", "Serilog", "2.12.0") with { Files = ["c/c.csproj"] },
                Package("nuget", "System.Text.Json", "8.0.0") with { Files = ["a/packages.lock.json"] },
            ],
            ["nuget"],
            UnreadSources.None,
            CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [], ["nuget"], new UnreadSources([], ["b/b.csproj"]), CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["Newtonsoft.Json"])
            .Because("a file that can't be read says nothing about its own packages, and nothing about the others'");
    }

    [Test]
    public async Task Replace_AVersionStillFoundElsewhere_RemembersTheFailedManifest()
    {
        var both = Package("nuget", "Newtonsoft.Json", "12.0.3") with { Files = ["a/a.csproj", "b/b.csproj"] };
        var unread = new UnreadSources([], ["b/b.csproj"]);
        await _store.ReplaceAsync(DiscoveryFilter.None, [both], [], UnreadSources.None, CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [both with { Files = ["a/a.csproj"] }], [], unread, CancellationToken.None);
        await _store.ReplaceAsync(DiscoveryFilter.None, [], [], unread, CancellationToken.None);

        await Assert.That((await _store.ListAsync(CancellationToken.None)).Single().Files).IsEquivalentTo(["b/b.csproj"]);
    }

    [Test]
    [Arguments("1.0.0")]
    [Arguments("2.0.0")]
    public async Task Replace_APackageAnUnreadFileGetsFromAPrivateFeed_StaysPrivateAtEveryVersion(string storedVersion)
    {
        const string privateFeed = "https://feeds.example.com/v3/index.json";
        var stored = Package("nuget", "Contoso.Internal", storedVersion) with { Files = ["b/b.csproj"], SourceFeedUrl = privateFeed };
        var found = Package("nuget", "contoso.internal") with { Files = ["a/a.csproj"], SourceFeedUrl = NuGetEcosystem.DefaultRegistryUrl };
        var unread = new UnreadSources([], ["b/b.csproj"]);
        await _store.ReplaceAsync(DiscoveryFilter.None, [stored], [], UnreadSources.None, CancellationToken.None);

        await _store.ReplaceAsync(DiscoveryFilter.None, [found], [], unread, CancellationToken.None);
        var merged = await _store.ListAsync(CancellationToken.None);
        await _store.ReplaceAsync(DiscoveryFilter.None, [], [], unread, CancellationToken.None);
        var kept = await _store.ListAsync(CancellationToken.None);

        await Assert.That(merged.Concat(kept).Select(p => p.SourceFeedUrl).Distinct()).IsEquivalentTo([privateFeed])
            .Because("a public feed would send the name to the public advisory service");
    }

    [Test]
    public async Task Replace_APrivatePackageWhoseFilesWereAllRead_TakesTheFeedFoundNow()
    {
        var stored = Package("npm", "minimist") with { SourceFeedUrl = "https://npm.example.com/" };
        await _store.ReplaceAsync(DiscoveryFilter.None, [stored], [], UnreadSources.None, CancellationToken.None);

        await _store.ReplaceAsync(
            DiscoveryFilter.None, [Package("npm", "minimist")], [], new UnreadSources([], ["c/package.json"]), CancellationToken.None);

        await Assert.That((await _store.ListAsync(CancellationToken.None)).Single().SourceFeedUrl)
            .IsEqualTo("https://registry.npmjs.org/");
    }

    [Test]
    public async Task Replace_ScopedWithAnUnreadManifest_KeepsWhatItMayDeclareAndEverythingOutsideTheScope()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [
                Package("nuget", "Serilog", "2.12.0") with { Files = ["b/b.csproj"] },
                Package("nuget", "Polly", "7.0.0") with { Files = ["a/a.csproj"] },
                Package("npm", "minimist"),
            ],
            [],
            UnreadSources.None,
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["nuget"], null), [], [], new UnreadSources([], ["b/b.csproj"]), CancellationToken.None);

        await Assert.That((await _store.ListAsync(CancellationToken.None)).Select(p => p.Identifier))
            .IsEquivalentTo(["Serilog", "minimist"]);
    }

    [Test]
    public async Task Replace_EcosystemScoped_ReplacesOnlyThatEcosystemIgnoringCase()
    {
        await _store.ReplaceAsync(
            DiscoveryFilter.None,
            [Package("npm", "minimist"), Package("nuget", "System.Text.Json")],
            ["npm", "nuget"],
            UnreadSources.None,
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["NPM"], null), [Package("npm", "debug")], [], UnreadSources.None, CancellationToken.None);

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
            UnreadSources.None,
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["npm"], "mini*"), [], [], UnreadSources.None, CancellationToken.None);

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
            UnreadSources.None,
            CancellationToken.None);

        await _store.ReplaceAsync(
            new DiscoveryFilter(["npm"], "mini*", "DEBUG"), [], [], UnreadSources.None, CancellationToken.None);

        var read = await _store.ListAsync(CancellationToken.None);
        await Assert.That(read.Select(p => p.Identifier)).IsEquivalentTo(["chalk"]);
    }
}
