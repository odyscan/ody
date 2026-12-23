using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.NuGet.Scanner.Tests.Fakes;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed class NuGetScannerServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddNuGetScanner_CalledTwice_RegistersOneMetadataComparer()
    {
        var provider = new ServiceCollection().AddNuGetScanner().AddNuGetScanner().BuildServiceProvider();

        var comparers = provider.GetServices<IVersionMetadataComparer>();

        await Assert.That(comparers).HasSingleItem();
        await Assert.That(comparers.Single()).IsTypeOf<NuGetVersionMetadataComparer>();
    }

    [Test]
    public async Task AddNuGetScanner_RegistersTheEnrichmentSourceDiscoverer()
    {
        var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNuGetScanner()
            .BuildServiceProvider();

        var discoverers = provider.GetServices<IEnrichmentSourceDiscoverer>();

        await Assert.That(discoverers.Count(d => d.Ecosystem == "nuget")).IsEqualTo(1);
    }

    [Test]
    public async Task AddNuGetScanner_CalledTwice_RegistersOneDiscoverer()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNuGetScanner()
            .AddNuGetScanner()
            .BuildServiceProvider();

        var discoverers = provider.GetServices<IEnrichmentSourceDiscoverer>().ByEcosystem();

        await Assert.That(discoverers.Keys).IsEquivalentTo(["nuget"]).Because("a host may compose the setup twice; the discoverers are keyed by ecosystem, which refuses a second copy");
    }

    [Test]
    public async Task AddNuGetScanner_RegistersTheMetadataEnricherUnderTheNuGetKey()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ILinkedNotesReader>(new FakeLinkedNotesReader())
            .AddNuGetScanner()
            .BuildServiceProvider();

        var enricher = provider.GetRequiredKeyedService<IVersionEnricher>(ScanSourceType.NuGet);

        await Assert.That(enricher).IsTypeOf<NuGetMetadataEnricher>();
    }
}
