using Microsoft.Extensions.Logging.Abstractions;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class DirectoryPackagesPropsDiscovererTests
{
    private static readonly DirectoryPackagesPropsDiscoverer Discoverer = new(NullLogger<DirectoryPackagesPropsDiscoverer>.Instance);

    [Test]
    [Arguments("Directory.Packages.props")]
    [Arguments("path/to/Directory.Packages.props")]
    [Arguments("DIRECTORY.PACKAGES.PROPS")]
    public async Task CanHandle_DirectoryPackagesProps_ReturnsTrue(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsTrue();
    }

    [Test]
    [Arguments("App.csproj")]
    [Arguments("packages.config")]
    [Arguments("Directory.Build.props")]
    [Arguments("package.json")]
    public async Task CanHandle_OtherFiles_ReturnsFalse(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_PackageVersionWithAttribute_ReturnsIntegration()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        var pkg = result.Integrations[0];
        await Assert.That(pkg.Identifier).IsEqualTo("FluentValidation");
        await Assert.That(pkg.Version).IsEqualTo("12.1.1");
        await Assert.That(pkg.Ecosystem).IsEqualTo("nuget");
        await Assert.That(pkg.SourceFilePath).IsEqualTo("Directory.Packages.props");
        await Assert.That(pkg.SourceUrl).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task DiscoverAsync_PackageVersion_MetadataIsNull()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.Integrations[0].Metadata).IsNull().Because("central versions apply to every target framework");
    }

    [Test]
    public async Task DiscoverAsync_PackageVersionWithChildElement_ReturnsIntegration()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Newtonsoft.Json">
                  <Version>13.0.3</Version>
                </PackageVersion>
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsEqualTo("13.0.3");
    }

    [Test]
    public async Task DiscoverAsync_ExactVersion_IsPresent()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="SomePackage" Version="3.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.Integrations[0].Version).IsEqualTo("3.0.0");
    }

    [Test]
    public async Task DiscoverAsync_MinInclusiveRange_ResolvesToTheFloor()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="SomePackage" Version="[9.0,)" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsEqualTo("9.0.0");
    }

    [Test]
    public async Task DiscoverAsync_MultiplePackages_ReturnsAll()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Include="PackageA" Version="1.0.0" />
                <PackageVersion Include="PackageB" Version="2.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(2);
    }

    [Test]
    public async Task DiscoverAsync_MalformedXml_ReturnsEmptyAndSaysTheParseFailed()
    {
        var result = await Discoverer.DiscoverAsync("<<not xml>>", "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyFile_ReturnsEmpty()
    {
        var result = await Discoverer.DiscoverAsync(string.Empty, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_PackageVersionWithNoId_SkipsJustThatEntry()
    {
        var xml = """
            <Project>
              <ItemGroup>
                <PackageVersion Version="1.0.0" />
                <PackageVersion Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "Directory.Packages.props", CancellationToken.None);

        await Assert.That(result.ParseFailed).IsFalse();
        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["FluentValidation"]);
    }
}
