using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class DirectoryBuildPropsDiscovererTests
{
    private static readonly DirectoryBuildPropsDiscoverer Discoverer =
        new(NullLogger<DirectoryBuildPropsDiscoverer>.Instance);

    [Test]
    public async Task Role_IsEnvironmentContext()
    {
        await Assert.That(Discoverer.Role).IsEqualTo(ManifestRole.EnvironmentContext);
    }

    [Test]
    public async Task FileNames_IsDirectoryBuildProps()
    {
        await Assert.That(Discoverer.FileNames).Contains("Directory.Build.props");
    }

    [Test]
    [Arguments("Directory.Build.props")]
    [Arguments("src/Directory.Build.props")]
    [Arguments("src/directory.build.PROPS")]
    public async Task CanHandle_DirectoryBuildProps_ReturnsTrue(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsTrue();
    }

    [Test]
    [Arguments("MyProject.csproj")]
    [Arguments("Directory.Packages.props")]
    [Arguments("Directory.Build.targets")]
    public async Task CanHandle_OtherFiles_ReturnsFalse(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_TargetFramework_IsReadAsAPropertyWithNoIntegrations()
    {
        const string content = "<Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>";

        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.Properties!).IsEquivalentTo([new DeclaredProperty("TargetFramework", "net8.0")]);
    }

    [Test]
    [Arguments("", false)]
    [Arguments("   ", false)]
    [Arguments("not xml <<<", true)]
    public async Task DiscoverAsync_EmptyOrMalformed_SetsNoProperties(string content, bool parseFailed)
    {
        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.ParseFailed).IsEqualTo(parseFailed);
        await Assert.That(result.Properties).IsNull();
    }
}
