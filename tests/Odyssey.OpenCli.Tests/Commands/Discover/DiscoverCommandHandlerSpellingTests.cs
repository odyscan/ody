using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Discover.DiscoverCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed class DiscoverCommandHandlerSpellingTests : IDisposable
{
    private readonly DiscoverCommandHandlerFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task RunAsync_NuGetNameInAnotherLetterCaseThanStored_KeepsTheRowAndItsTrackingChoice()
    {
        var stored = await SeedAsync("nuget", "Newtonsoft.Json", tracked: false);

        await DiscoverAsync("nuget", "newtonsoft.json");

        var entry = (await _fixture.ReadIntegrationsAsync()).Single();
        await Assert.That(entry.Id).IsEqualTo(stored.Id);
        await Assert.That(entry.Identifier).IsEqualTo("Newtonsoft.Json");
        await Assert.That(entry.IsTracked).IsFalse();
        await Assert.That(entry.ResolvedVersion).IsEqualTo("13.0.3");
    }

    [Test]
    public async Task RunAsync_NpmNameInAnotherLetterCaseThanStored_IsAnotherPackage()
    {
        await SeedAsync("npm", "JSONStream", tracked: true);

        await DiscoverAsync("npm", "jsonstream");

        await Assert.That((await _fixture.ReadIntegrationsAsync()).Select(i => i.Identifier)).IsEquivalentTo(["jsonstream"]);
    }

    [Test]
    [Arguments(true, false, "Newtonsoft.Json")]
    [Arguments(false, true, "newtonsoft.json")]
    [Arguments(true, true, "newtonsoft.json")]
    public async Task RunAsync_BothSpellingsStored_KeepsATrackedOneThenTheOneInTheCode(
        bool upperTracked, bool lowerTracked, string kept)
    {
        await SeedAsync("nuget", "Newtonsoft.Json", upperTracked);
        await SeedAsync("nuget", "newtonsoft.json", lowerTracked);

        await DiscoverAsync("nuget", "newtonsoft.json");

        var entry = (await _fixture.ReadIntegrationsAsync()).Single();
        await Assert.That(entry.Identifier).IsEqualTo(kept);
        await Assert.That(entry.IsTracked).IsTrue().Because("a package the user still tracks must stay in the scans");
    }

    private Task<int> DiscoverAsync(string ecosystem, string name) =>
        _fixture.RunAsync(new FakeDiscoveryEngine([Integration(ecosystem, name, "13.0.3")]), new DiscoverRun { Prune = true });

    private async Task<InventoryEntry> SeedAsync(string ecosystem, string name, bool tracked)
    {
        await _fixture.SeedIntegrationAsync(ecosystem, name, "13.0.1");
        var entry = (await _fixture.ReadIntegrationsAsync()).Single(i => i.Identifier == name);
        await _fixture.Store.SetTrackingAsync([entry.Id], tracked, CancellationToken.None);
        return entry;
    }
}
