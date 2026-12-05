using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Commands.Discover.DiscoverCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed class DiscoverCommandHandlerReviewTests : IDisposable
{
    private readonly DiscoverCommandHandlerFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task RunAsync_InteractiveNoFlags_KeepsAbsentAndWritesNoHint()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var prompt = new FakeTrackingReviewPrompt();
        var error = new StringWriter();

        var exitCode = await RunInteractiveAsync(engine, prompt, new() { Error = error });
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        await Assert.That(prompt.Calls).IsEqualTo(1);
        await Assert.That(error.ToString()).DoesNotContain("no longer in the code")
            .Because("an interactive run shows absent integrations in the review instead of a hint");
        var stale = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Stale.Package");
        await Assert.That(stale.IsTracked).IsTrue();
    }

    [Test]
    public async Task RunAsync_Interactive_ReviewCarriesNewAndRemovedRows()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var prompt = new FakeTrackingReviewPrompt();

        await RunInteractiveAsync(engine, prompt);

        var rows = prompt.LastReview!.Groups.SelectMany(g => g.Rows).ToList();
        await Assert.That(rows.Single(r => r.Identifier == "Polly").State).IsEqualTo(ReviewState.New);
        await Assert.That(rows.Single(r => r.Identifier == "Stale.Package").State).IsEqualTo(ReviewState.Removed);
    }

    [Test]
    public async Task RunAsync_InteractiveUntrackAbsent_RemovedRowReflectsUntracked()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var prompt = new FakeTrackingReviewPrompt();

        await RunInteractiveAsync(engine, prompt, new() { UntrackAbsent = true });

        var stale = prompt.LastReview!.Groups.SelectMany(g => g.Rows).Single(r => r.Identifier == "Stale.Package");
        await Assert.That(stale.State).IsEqualTo(ReviewState.Removed);
        await Assert.That(stale.IsTracked).IsFalse()
            .Because("the review is built after reconciling");
    }

    [Test]
    public async Task RunAsync_InteractivePrune_ReviewOmitsPrunedRow()
    {
        await SeedIntegrationAsync("nuget", "Stale.Package", "1.0.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var prompt = new FakeTrackingReviewPrompt();

        await RunInteractiveAsync(engine, prompt, new() { Prune = true });

        var identifiers = prompt.LastReview!.Groups.SelectMany(g => g.Rows).Select(r => r.Identifier).ToHashSet();
        await Assert.That(identifiers).DoesNotContain("Stale.Package");
        await Assert.That(identifiers).Contains("Polly");
    }

    [Test]
    public async Task RunAsync_Interactive_AppliesUntrackFromReview()
    {
        await SeedIntegrationAsync("nuget", "Polly", "8.4.0");
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var prompt = new FakeTrackingReviewPrompt([new TrackingChange("nuget", "Polly", IsTracked: false)]);

        var exitCode = await RunInteractiveAsync(engine, prompt);
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var polly = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Polly");
        await Assert.That(polly.IsTracked).IsFalse();
    }

    private Task<int> RunInteractiveAsync(IDiscoveryEngine engine, ITrackingReviewPrompt prompt, DiscoverRun? run = null) =>
        _fixture.RunAsync(engine, (run ?? new()) with { Prompt = prompt, Interactive = true });

    private Task SeedIntegrationAsync(string ecosystem, string name, string version) =>
        _fixture.SeedIntegrationAsync(ecosystem, name, version);

    private Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync() => _fixture.ReadIntegrationsAsync();
}
