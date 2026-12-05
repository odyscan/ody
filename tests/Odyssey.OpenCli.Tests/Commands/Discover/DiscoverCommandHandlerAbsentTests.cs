using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Discover.DiscoverCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed class DiscoverCommandHandlerAbsentTests : IDisposable
{
    private readonly DiscoverCommandHandlerFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task RunAsync_PlainDiscover_DoesNotDeleteAbsentIntegrations()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");

        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var exitCode = await RunAsync(engine);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var names = (await ReadIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Stale.Package", "Polly"]);
    }

    [Test]
    public async Task RunAsync_WithPrune_DeletesIntegrationsAbsentFromResult()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");

        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var exitCode = await RunAsync(engine, prune: true);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var names = (await ReadIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Polly"]);
    }

    [Test]
    public async Task RunAsync_WithPrune_KeepsAnEcosystemWhoseManifestFailedToParse()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        await SeedIntegrationAsync("npm", "react", "18.2.0");

        var engine = new FakeDiscoveryEngine(
            new RepositoryDiscovery([Integration("nuget", "Polly", "8.4.0")], [], []) { FailedManifestEcosystems = ["npm"] });

        var exitCode = await RunAsync(engine, prune: true);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var names = (await ReadIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Polly", "react"]);
    }

    [Test]
    public async Task RunAsync_WithPrune_RespectsEcosystemScope()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        await SeedIntegrationAsync("npm", "react", "18.2.0");

        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var exitCode = await RunAsync(engine, filter: new DiscoveryFilter(["nuget"], null), prune: true);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var names = (await ReadIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Polly", "react"]);
    }

    [Test]
    public async Task RunAsync_WithUntrackAbsent_KeepsAbsentIntegrationsButStopsTrackingThem()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");

        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var exitCode = await RunAsync(engine, untrackAbsent: true);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Identifier == "Stale.Package").IsTracked).IsFalse();
        await Assert.That(integrations.Single(i => i.Identifier == "Polly").IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_PruneAndUntrackAbsentTogether_ReturnsInvalidUsage()
    {
        var engine = new FakeDiscoveryEngine([]);
        var error = new StringWriter();

        var exitCode = await RunAsync(engine, prune: true, untrackAbsent: true, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(error.ToString()).Contains("--prune");
        await Assert.That(error.ToString()).Contains("--untrack-absent");
    }

    [Test]
    public async Task RunAsync_NonInteractiveAbsentIntegrations_KeepsThemAndWritesHint()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var error = new StringWriter();

        var exitCode = await RunAsync(engine, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Identifier == "Stale.Package").IsTracked).IsTrue();
        await Assert.That(error.ToString()).Contains("no longer in the code");
        await Assert.That(error.ToString()).Contains("--prune");
    }

    [Test]
    public async Task RunAsync_PruneFlag_DeletesAbsentIntegrations()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var error = new StringWriter();

        var exitCode = await RunAsync(engine, prune: true, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var names = (await ReadIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Polly"]);
        await Assert.That(error.ToString()).Contains("removed 1 integration(s)")
            .Because("a deletion is a result, not a diagnostic, so it shows without --verbose");
    }

    [Test]
    public async Task RunAsync_UntrackAbsentFlag_MarksAbsentNonTracked()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var error = new StringWriter();

        var exitCode = await RunAsync(engine, untrackAbsent: true, error: error);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var stale = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Stale.Package");
        await Assert.That(stale.IsTracked).IsFalse();
        await Assert.That(error.ToString()).Contains("stopped tracking 1 integration(s)");
    }

    private Task<int> RunAsync(
        IDiscoveryEngine engine,
        DiscoveryFilter? filter = null,
        bool prune = false,
        bool untrackAbsent = false,
        TextWriter? error = null) =>
        _fixture.RunAsync(engine, new()
        {
            Filter = filter,
            Prune = prune,
            UntrackAbsent = untrackAbsent,
            Error = error,
        });

    private Task SeedIntegrationAsync(string ecosystem, string name, string version) =>
        _fixture.SeedIntegrationAsync(ecosystem, name, version);

    private Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync() => _fixture.ReadIntegrationsAsync();
}
