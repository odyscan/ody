using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class TargetFrameworkMonikerContextDiscovererTests
{
    private static readonly TargetFrameworkMonikerContextDiscoverer Discoverer =
        new(NullLogger<TargetFrameworkMonikerContextDiscoverer>.Instance);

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
    public async Task DiscoverAsync_LiteralSingleTargetFramework_ProducesValueAndNoIntegrations()
    {
        const string content = "<Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>";

        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.EnvironmentContextValue).IsEqualTo("net8.0");
    }

    [Test]
    public async Task DiscoverAsync_MultiTargeting_JoinsMonikersWithSemicolon()
    {
        const string content =
            "<Project><PropertyGroup><TargetFrameworks>net8.0;net9.0</TargetFrameworks></PropertyGroup></Project>";

        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.EnvironmentContextValue).IsEqualTo("net8.0;net9.0");
    }

    [Test]
    [Arguments("<Project><PropertyGroup><TargetFramework></TargetFramework></PropertyGroup></Project>")]
    [Arguments("<Project><PropertyGroup><TargetFramework>$(DefaultTfm)</TargetFramework></PropertyGroup></Project>")]
    [Arguments("<Project><PropertyGroup><TargetFramework>net$(Major).0</TargetFramework></PropertyGroup></Project>")]
    [Arguments("<Project><PropertyGroup><PackageId>X</PackageId></PropertyGroup></Project>")]
    public async Task DiscoverAsync_NoLiteralTargetFramework_IsBoundaryWithEmptyValue(string content)
    {
        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.EnvironmentContextValue).IsEqualTo(string.Empty).Because("the empty string stops projects below from inheriting a farther ancestor's framework");
    }

    [Test]
    [Arguments("<Project><PropertyGroup Condition=\"'$(IsTestProject)'=='true'\"><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>")]
    [Arguments("<Project><PropertyGroup><TargetFramework Condition=\"'$(X)'=='y'\">net8.0</TargetFramework></PropertyGroup></Project>")]
    [Arguments("<Project><PropertyGroup Condition=\"'$(X)'=='y'\"><TargetFrameworks>net8.0;net9.0</TargetFrameworks></PropertyGroup></Project>")]
    public async Task DiscoverAsync_ConditionedTargetFramework_IsBoundaryWithEmptyValue(string content)
    {
        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.EnvironmentContextValue).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("not xml <<<")]
    public async Task DiscoverAsync_EmptyOrMalformed_IsBoundaryWithEmptyValue(string content)
    {
        var result = await Discoverer.DiscoverAsync(content, "Directory.Build.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.EnvironmentContextValue).IsEqualTo(string.Empty);
    }
}
