using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm;
using Odyssey.NuGet;

namespace Odyssey.Orchestration.Discovery.Tests;

/// <summary>
/// Each ecosystem's discoverer and scanner registration share one key constant, so the two cannot drift apart
/// by casing.
/// </summary>
public sealed class EcosystemKeyTests
{
    [Test]
    public async Task CanonicalKeys_AreLowerKebab()
    {
        await Assert.That(NuGetEcosystem.Key).IsEqualTo("nuget");
        await Assert.That(NpmEcosystem.Key).IsEqualTo("npm");
    }

    [Test]
    public async Task AddIntegrationDiscovery_RegistersDiscoverersUnderCanonicalNuGetKey()
    {
        await using var provider = BuildDiscoveryProvider();

        var discoverers = provider
            .GetKeyedServices<IProjectFileDiscoverer>(NuGetEcosystem.Key)
            .ToList();

        await Assert.That(discoverers).IsNotEmpty();
        await Assert.That(discoverers.Select(d => d.GetType().Name))
            .Contains("SdkProjectFileDiscoverer");
    }

    [Test]
    public async Task AddIntegrationDiscovery_RegistersDiscoverersUnderCanonicalNpmKey()
    {
        await using var provider = BuildDiscoveryProvider();

        var discoverers = provider
            .GetKeyedServices<IProjectFileDiscoverer>(NpmEcosystem.Key)
            .ToList();

        await Assert.That(discoverers).IsNotEmpty();
        await Assert.That(discoverers.Select(d => d.GetType().Name))
            .Contains("PackageJsonDiscoverer");
    }

    private static ServiceProvider BuildDiscoveryProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddIntegrationDiscovery();
        return services.BuildServiceProvider();
    }
}
