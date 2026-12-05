using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Discovery;
using Odyssey.Npm.Scanner;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmDiscoveryServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddNpmDiscovery_EnrichmentClient_EnablesAutomaticDecompression()
    {
        using var provider = new ServiceCollection()
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var primaryHandler = ResolvePrimaryHandler(provider, "NpmEnrichmentDiscovery");

        await Assert.That(primaryHandler.AutomaticDecompression).IsEqualTo(DecompressionMethods.All);
    }

    [Test]
    public async Task AddNpmDiscovery_RegistersDiscovererViaInterface()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var npmDiscoverers = provider
            .GetServices<IEnrichmentSourceDiscoverer>()
            .Count(d => d.Ecosystem == "npm");

        await Assert.That(npmDiscoverers).IsEqualTo(1);
    }

    [Test]
    public async Task AddNpmDiscovery_CalledTwice_RegistersOneDiscoverer()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNpmDiscovery()
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var discoverers = provider.GetServices<IEnrichmentSourceDiscoverer>().ByEcosystem();

        await Assert.That(discoverers.Keys).IsEquivalentTo(["npm"]).Because("discoverers are keyed by ecosystem, which refuses a second copy");
    }

    [Test]
    public async Task AddNpmDiscovery_RegistersEveryProjectFileDiscovererUnderTheNpmKey()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var types = provider.GetKeyedServices<IProjectFileDiscoverer>(NpmEcosystem.Key)
            .Select(d => d.GetType())
            .ToList();

        await Assert.That(types).IsEquivalentTo(new[]
        {
            typeof(PackageJsonDiscoverer),
            typeof(PackageLockDiscoverer),
            typeof(YarnLockDiscoverer),
            typeof(PnpmLockDiscoverer),
            typeof(NodeVersionContextDiscoverer),
        });
    }

    [Test]
    public async Task AddNpmDiscovery_OnItsOwn_ResolvesTheConfigAndCredentialReaders()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var configReader = provider.GetService<NpmConfigReader>();
        var credentialReaders = provider.GetServices<IFeedCredentialReader>()
            .Where(r => r.Ecosystem == NpmEcosystem.Key);

        await Assert.That(configReader).IsNotNull();
        await Assert.That(credentialReaders).HasSingleItem();
    }

    private static SocketsHttpHandler ResolvePrimaryHandler(IServiceProvider provider, string name)
    {
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        return HttpMessageHandlerChain.ResolvePrimaryHandler(factory.CreateHandler(name));
    }

    [Test]
    public async Task AddNpmDiscovery_EnrichmentClient_IsBoundedAtThePackumentCap()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler("NpmEnrichmentDiscovery");
        var bound = HttpMessageHandlerChain.Find<BoundedResponseHandler>(handler);

        await Assert.That(bound).IsNotNull();
        await Assert.That(bound!.MaxResponseBytes)
            .IsEqualTo(NpmRegistryClient.MaxPackumentBytes)
            .Because("with decompression on, the cap stops a compression bomb before the parser, and discovery reads the same full packument");
    }

    [Test]
    [Arguments("NpmEnrichmentDiscovery", Tenancy.MultiTenant, true)]
    [Arguments("NpmEnrichmentDiscovery", Tenancy.SingleTenant, false)]
    public async Task AddNpmDiscovery_EnrichmentClient_IsScreenedAsUntrustedInput(
        string clientName, Tenancy tenancy, bool expectScreenedAboveTheFloor)
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddTenancy(tenancy)
            .AddNpmDiscovery()
            .BuildServiceProvider();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(clientName));

        await Assert.That(primary.UseProxy).IsEqualTo(!expectScreenedAboveTheFloor).Because("only the screening turns the ambient proxy off, so the proxy setting shows which one applied");
    }
}
