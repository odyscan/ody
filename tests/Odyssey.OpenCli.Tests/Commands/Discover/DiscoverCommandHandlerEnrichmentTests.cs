using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;
using ScannerSource = Odyssey.Abstractions.Scanner.DiscoveredEnrichmentSource;
using static Odyssey.OpenCli.Tests.Commands.Discover.DiscoverCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed class DiscoverCommandHandlerEnrichmentTests : IDisposable
{
    private readonly DiscoverCommandHandlerFixture _fixture = new();
    private readonly string _repoRoot;
    private readonly SqliteLocalStore _store;

    public DiscoverCommandHandlerEnrichmentTests()
    {
        _repoRoot = _fixture.RepoRoot;
        _store = _fixture.Store;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task RunAsync_DefaultEnrichment_PersistsResolvedSourcesAndStampsIntegration()
    {
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var discoverer = new FakeEnrichmentDiscoverer("nuget")
        {
            Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]),
        };
        var prober = new FakeEnrichmentProber
        {
            Result = [new ScannerSource(ScanSourceType.GitHubReleases, "https://github.com/App-vNext/Polly/releases", "GitHub Releases", "", true)],
        };

        var exitCode = await RunAsync(engine, scopeFactory: BuildScopeFactory(prober, discoverer));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var polly = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Polly");
        await Assert.That(polly.EnrichmentSourcesDiscoveredAt).IsNotNull();
        await Assert.That(discoverer.Calls).IsEqualTo(1);

        var sources = await _store.ListEnrichmentSourcesAsync(polly.Id, CancellationToken.None);
        await Assert.That(sources).Count().IsEqualTo(1);
        await Assert.That(sources[0].Url).IsEqualTo("https://github.com/App-vNext/Polly/releases");
    }

    [Test]
    public async Task RunAsync_DefaultEnrichmentNoSourcesFound_LeavesStampNullForRetry()
    {
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);

        var exitCode = await RunAsync(engine);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var polly = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Polly");
        await Assert.That(polly.EnrichmentSourcesDiscoveredAt).IsNull()
            .Because("with no discoverer the resolver returns nothing, "
                + "and an empty result is not stamped so the next run retries it");
        var sources = await _store.ListEnrichmentSourcesAsync(polly.Id, CancellationToken.None);
        await Assert.That(sources).IsEmpty();
    }

    [Test]
    public async Task RunAsync_NoEnrichment_SkipsResolutionAndLeavesStampNull()
    {
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var discoverer = new FakeEnrichmentDiscoverer("nuget")
        {
            Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]),
        };

        var exitCode = await RunAsync(engine, noEnrichment: true, scopeFactory: BuildScopeFactory(null, discoverer));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var polly = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Polly");
        await Assert.That(polly.EnrichmentSourcesDiscoveredAt).IsNull().Because("the next scan backfills it");
        await Assert.That(discoverer.Calls).IsEqualTo(0);
        var sources = await _store.ListEnrichmentSourcesAsync(polly.Id, CancellationToken.None);
        await Assert.That(sources).IsEmpty();
    }

    [Test]
    public async Task RunAsync_AlreadyResolved_RediscoverDoesNotReprobe()
    {
        await _store.InitializeAsync(CancellationToken.None);
        await SeedIntegrationAsync("nuget", "Polly", "8.4.0");
        var polly = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Polly");
        await _store.SaveEnrichmentSourcesAsync(
            polly.Id,
            [new ScannerSource(ScanSourceType.GitHubReleases, "https://github.com/App-vNext/Polly/releases", "GitHub Releases", "", true)],
            DateTime.UtcNow,
            CancellationToken.None);

        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.1")]);
        var discoverer = new FakeEnrichmentDiscoverer("nuget")
        {
            Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]),
        };

        var exitCode = await RunAsync(engine, scopeFactory: BuildScopeFactory(null, discoverer));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(discoverer.Calls).IsEqualTo(0);
        var sources = await _store.ListEnrichmentSourcesAsync(polly.Id, CancellationToken.None);
        await Assert.That(sources).Count().IsEqualTo(1);
    }

    [Test]
    public async Task RunAsync_EnrichmentResolveThrows_DegradesGracefullyAndLeavesStampNull()
    {
        var engine = new FakeDiscoveryEngine([Integration("nuget", "Polly", "8.4.0")]);
        var discoverer = new FakeEnrichmentDiscoverer("nuget")
        {
            Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]),
        };
        var prober = new FakeEnrichmentProber { Throw = new InvalidOperationException("network down") };

        var exitCode = await RunAsync(engine, scopeFactory: BuildScopeFactory(prober, discoverer));

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var polly = (await ReadIntegrationsAsync()).Single(i => i.Identifier == "Polly");
        await Assert.That(polly.EnrichmentSourcesDiscoveredAt).IsNull().Because("the next scan retries it");
        var sources = await _store.ListEnrichmentSourcesAsync(polly.Id, CancellationToken.None);
        await Assert.That(sources).IsEmpty();
    }

    [Test]
    public async Task RunAsync_Enrichment_ForwardsPersistedPrivateFeedToResolver()
    {
        await File.WriteAllTextAsync(Path.Combine(_repoRoot, "nuget.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="https://nuget.acme.internal/v3/index.json" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="acme">
                  <package pattern="Acme.*" />
                </packageSource>
              </packageSourceMapping>
            </configuration>
            """);

        var engine = new FakeDiscoveryEngine(
        [
            new ConsolidatedIntegration("nuget", "Acme.Widgets", "1.2.3",
                [new IntegrationOccurrence("src/App.csproj", null, "1.2.3", IsFrozen: true)]),
        ]);
        var discoverer = new FakeEnrichmentDiscoverer("nuget")
        {
            Hint = new EnrichmentHint([new UrlCandidate("https://github.com/acme/widgets", UrlKind.Repository)]),
        };

        await RunAsync(engine, scopeFactory: BuildScopeFactory(null, discoverer));

        await Assert.That(discoverer.Calls).IsEqualTo(1);
        await Assert.That(discoverer.LastPrimarySourceUrl).IsEqualTo("https://nuget.acme.internal/v3/index.json");
    }

    [Test]
    public async Task EnrichmentBackfill_SkipsEntryWithEmptyResolvedFeedUrl()
    {
        await _store.InitializeAsync(CancellationToken.None);
        var entry = await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Ecosystem = "nuget",
            Identifier = "Polly",
            ResolvedVersion = "8.4.0",
            DiscoveredAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            ResolvedFeedUrl = string.Empty,
        }, CancellationToken.None);

        var discoverer = new FakeEnrichmentDiscoverer("nuget")
        {
            Hint = new EnrichmentHint([new UrlCandidate("https://github.com/App-vNext/Polly", UrlKind.Repository)]),
        };
        var backfill = new EnrichmentSourceBackfill(
            NullLogger<EnrichmentSourceBackfill>.Instance, _store, BuildScopeFactory(null, discoverer));

        await backfill.RunAsync([entry], DateTime.UtcNow, CancellationToken.None);

        await Assert.That(discoverer.Calls).IsEqualTo(0)
            .Because("a row with no resolved feed would be probed at a wrong default feed");
        var fetched = await _store.FindIntegrationByIdAsync(entry.Id, CancellationToken.None);
        await Assert.That(fetched!.EnrichmentSourcesDiscoveredAt).IsNull();
    }

    private Task<int> RunAsync(
        IDiscoveryEngine engine,
        bool noEnrichment = false,
        IServiceScopeFactory? scopeFactory = null) =>
        _fixture.RunAsync(engine, new() { NoEnrichment = noEnrichment, ScopeFactory = scopeFactory });

    private IServiceScopeFactory BuildScopeFactory(
        FakeEnrichmentProber? prober = null,
        params FakeEnrichmentDiscoverer[] discoverers) =>
        _fixture.BuildScopeFactory(prober, discoverers);

    private Task SeedIntegrationAsync(string ecosystem, string name, string version) =>
        _fixture.SeedIntegrationAsync(ecosystem, name, version);

    private Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync() => _fixture.ReadIntegrationsAsync();
}
