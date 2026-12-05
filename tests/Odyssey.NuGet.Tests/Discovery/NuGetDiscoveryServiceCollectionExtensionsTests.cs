using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetDiscoveryServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider() => new ServiceCollection()
        .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
        .AddNuGetDiscovery()
        .BuildServiceProvider();

    [Test]
    public async Task AddNuGetDiscovery_RegistersEveryProjectFileDiscovererUnderTheNuGetKey()
    {
        using var provider = BuildProvider();

        var discoverers = provider.GetKeyedServices<IProjectFileDiscoverer>(NuGetEcosystem.Key);

        await Assert.That(discoverers.Select(d => d.GetType())).IsEquivalentTo([
            typeof(SdkProjectFileDiscoverer),
            typeof(PackagesConfigDiscoverer),
            typeof(DirectoryPackagesPropsDiscoverer),
            typeof(DotnetToolsManifestDiscoverer),
            typeof(PackagesLockDiscoverer),
            typeof(TargetFrameworkMonikerContextDiscoverer),
        ]);
    }

    [Test]
    public async Task AddNuGetDiscovery_Alone_ResolvesTheConfigAndCredentialReaders()
    {
        using var provider = BuildProvider();

        await Assert.That(provider.GetService<NuGetConfigReader>()).IsNotNull();
        await Assert.That(provider.GetServices<IFeedCredentialReader>().Select(r => r.Ecosystem)).IsEquivalentTo(["nuget"]).Because("no other ecosystem registers the file system or the trust policy first");
    }
}
