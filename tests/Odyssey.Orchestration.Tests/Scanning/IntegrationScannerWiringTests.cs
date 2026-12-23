using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Discovery;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.Orchestration.Tests.Scanning;

public sealed class IntegrationScannerWiringTests
{
    [Test]
    public async Task AddIntegrationScanner_GitHubClient_SendsAUserAgent()
    {
        using var provider = BuildProvider(new ServiceCollection());

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(GitHubReleasesEnricher.HttpClientName);

        await Assert.That(client.DefaultRequestHeaders.UserAgent.ToString()).IsEqualTo("Odyssey-IntegrationScanner")
            .Because("GitHub rejects an API request that carries no User-Agent");
    }

    [Test]
    public async Task AddIntegrationScanner_RegistersTheGitHubEnrichersByKey()
    {
        using var provider = BuildProvider(new ServiceCollection());

        await Assert.That(provider.GetRequiredKeyedService<IVersionEnricher>(ScanSourceType.Changelog))
            .IsTypeOf<GitHubChangelogEnricher>();
        await Assert.That(provider.GetRequiredKeyedService<IVersionEnricher>(ScanSourceType.GitHubReleases))
            .IsTypeOf<GitHubReleasesEnricher>();
    }

    [Test]
    public async Task AddIntegrationScanner_GivesTheNuGetEnricherItsPageReader()
    {
        using var provider = BuildProvider(new ServiceCollection());

        await Assert.That(provider.GetRequiredKeyedService<IVersionEnricher>(ScanSourceType.NuGet)).IsNotNull();
        await Assert.That(provider.GetRequiredService<ILinkedNotesReader>()).IsTypeOf<LinkedNotesReader>();
    }

    [Test]
    public async Task AddIntegrationScanner_RegistersTheScanPipeline()
    {
        var services = new ServiceCollection()
            .AddSingleton(Substitute.For<IScanStore>())
            .AddSingleton(Substitute.For<IReportWriter>());
        using var provider = BuildProvider(services);
        using var scope = provider.CreateScope();

        await Assert.That(scope.ServiceProvider.GetService<ScanPipeline>()).IsNotNull()
            .Because("the host supplies only the store and the report writer");
    }

    [Test]
    public async Task AddIntegrationScannerAndDiscovery_RegisterEachEcosystemsFactsOnce()
    {
        using var provider = BuildProvider(new ServiceCollection().AddIntegrationDiscovery());

        var ecosystems = provider.GetRequiredService<Ecosystems>();

        await Assert.That(ecosystems.OsvIndexed).IsEquivalentTo(["nuget", "npm"])
            .Because("both setups register each engine's facts, and a second copy would make the lookup throw");
    }

    private static ServiceProvider BuildProvider(IServiceCollection services) =>
        services
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddIntegrationScanner()
            .BuildServiceProvider();
}
