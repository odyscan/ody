using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NodeVersionContextDiscovererTests
{
    private static readonly NodeVersionContextDiscoverer Discoverer = new();

    [Test]
    public async Task Role_IsEnvironmentContext()
    {
        await Assert.That(Discoverer.Role).IsEqualTo(ManifestRole.EnvironmentContext);
    }

    [Test]
    public async Task FileNames_AreNvmrcAndNodeVersion()
    {
        await Assert.That(Discoverer.FileNames).Contains(".nvmrc");
        await Assert.That(Discoverer.FileNames).Contains(".node-version");
    }

    [Test]
    [Arguments(".nvmrc")]
    [Arguments(".node-version")]
    [Arguments("packages/web/.nvmrc")]
    public async Task CanHandle_VersionFiles_ReturnsTrue(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsTrue();
    }

    [Test]
    public async Task CanHandle_PackageJson_ReturnsFalse()
    {
        await Assert.That(Discoverer.CanHandle("package.json")).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_TrimsContent_ProducesContextValueAndNoIntegrations()
    {
        var result = await Discoverer.DiscoverAsync("20\n", ".nvmrc", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.EnvironmentContextValue).IsEqualTo("20");
    }

    [Test]
    [Arguments("")]
    [Arguments("   \n  ")]
    public async Task DiscoverAsync_EmptyOrWhitespace_CarriesNoValue(string content)
    {
        var result = await Discoverer.DiscoverAsync(content, ".nvmrc", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.EnvironmentContextValue).IsNull();
    }
}
