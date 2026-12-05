using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Providers;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Orchestration.Scanning.Probers;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class IntegrationDiscoveryServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddIntegrationDiscovery_RegistersTheUnifiedEngine()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();

        await Assert.That(services.Any(d => d.ServiceType == typeof(IDiscoveryEngine))).IsTrue();
    }

    [Test]
    public async Task AddIntegrationDiscovery_RegistersOnlyTheLocalSourceResolver()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();

        await using var provider = services.BuildServiceProvider();
        var resolvers = provider.GetServices<IDiscoveryFileProviderResolver>().ToList();

        await Assert.That(resolvers).Count().IsEqualTo(1).Because("any remote resolver is the host's to register");
        await Assert.That(resolvers[0].GetType().Name).IsEqualTo("LocalDiscoveryFileProviderResolver");
        await Assert.That(resolvers[0].CanResolve(new DiscoveryRequest { Source = "." })).IsTrue();
    }

    [Test]
    [Arguments("package.json")]
    [Arguments("pnpm-lock.yaml")]
    [Arguments(".nvmrc")]
    [Arguments("Directory.Packages.props")]
    [Arguments("dotnet-tools.json")]
    [Arguments("App.csproj")]
    [Arguments("App.fsproj")]
    public async Task AddIntegrationDiscovery_ManifestFilter_MatchesTheDiscoverersFiles(string fileName)
    {
        await using var provider = BuildDiscoveryProvider();

        await Assert.That(provider.GetRequiredService<ManifestFilter>().IsManifest(fileName)).IsTrue();
    }

    [Test]
    public async Task AddIntegrationDiscovery_ManifestFilter_SkipsFilesNoDiscovererClaims()
    {
        await using var provider = BuildDiscoveryProvider();

        await Assert.That(provider.GetRequiredService<ManifestFilter>().IsManifest("Program.cs")).IsFalse();
    }

    [Test]
    public async Task AddIntegrationDiscovery_ManifestFilter_WalksIntoTheDiscoverersDotFolders()
    {
        await using var provider = BuildDiscoveryProvider();

        await Assert.That(provider.GetRequiredService<ManifestFilter>().AllowedDotDirectories)
            .IsEquivalentTo([".config"]);
    }

    private static ServiceProvider BuildDiscoveryProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task AddIntegrationDiscovery_DoesNotRegisterHostSuppliedDiscoverers()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();

        var serviceTypeNamesFromUnreferencedHostAssemblies = services.Select(d => d.ServiceType.Name).ToList();

        await Assert.That(serviceTypeNamesFromUnreferencedHostAssemblies).DoesNotContain("IDiscoveryService");
        await Assert.That(serviceTypeNamesFromUnreferencedHostAssemblies).DoesNotContain("IIntegrationDiscoverer");
        await Assert.That(serviceTypeNamesFromUnreferencedHostAssemblies).DoesNotContain("IDiscoveryFileProviderFactory");

        var implTypeNames = services
            .Select(d => d.ImplementationType?.Name)
            .Where(n => n is not null)
            .ToList();

        await Assert.That(implTypeNames).DoesNotContain("ManifestDiscoverer");
        await Assert.That(implTypeNames).DoesNotContain("AiCodeDiscoverer");
        await Assert.That(implTypeNames).DoesNotContain("AsyncRestDiscoverer");
        await Assert.That(implTypeNames).DoesNotContain("RestApiCodeDiscoverer");
        await Assert.That(implTypeNames).DoesNotContain("GitHubDiscoveryFileProviderResolver");
    }

    [Test]
    public async Task AddIntegrationDiscovery_ResolvesTheEnrichmentResolverWithNoOpReuseProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        await Assert.That(scope.ServiceProvider.GetService<EnrichmentSourceResolver>()).IsNotNull();
        await Assert.That(scope.ServiceProvider.GetRequiredService<IKnownEnrichmentSourceProvider>())
            .IsTypeOf<NoOpKnownEnrichmentSourceProvider>();
    }

    [Test]
    public async Task AddIntegrationDiscovery_RegistersEnrichmentResolverAndReuseProviderAsScoped()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();

        var resolver = services.Single(d => d.ServiceType == typeof(EnrichmentSourceResolver));
        var reuseProvider = services.Single(d => d.ServiceType == typeof(IKnownEnrichmentSourceProvider));

        await Assert.That(resolver.Lifetime).IsEqualTo(ServiceLifetime.Scoped);
        await Assert.That(reuseProvider.Lifetime).IsEqualTo(ServiceLifetime.Scoped)
            .Because("a host may replace the no-op with a provider built on scoped services");
    }

    [Test]
    public async Task AddIntegrationDiscovery_WiresEnrichmentProberClientWithSingleUserAgent()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrationDiscovery();

        services.AddEnrichmentProber();

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("EnrichmentProber");

        await Assert.That(client.DefaultRequestHeaders.UserAgent).Count().IsEqualTo(1)
            .Because("a scanner plus discovery setup registers the prober twice");
        await Assert.That(client.DefaultRequestHeaders.UserAgent.ToString()).IsEqualTo("Odyssey-EnrichmentProber");
    }

    [Test]
    public async Task AddIntegrationDiscovery_ComposesEngineWithBothEcosystems()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();

        await using var provider = services.BuildServiceProvider();

        var engine = provider.GetService<IDiscoveryEngine>();
        var ecosystems = provider.GetServices<IEcosystemDiscoverer>().Select(e => e.Ecosystem).ToList();

        await Assert.That(engine).IsNotNull();
        await Assert.That(ecosystems).IsEquivalentTo(["nuget", "npm"]);
    }
}
