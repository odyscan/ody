using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class SdkProjectFileDiscovererTests
{
    private static readonly SdkProjectFileDiscoverer Discoverer = new(NullLogger<SdkProjectFileDiscoverer>.Instance);

    [Test]
    [Arguments("MyProject.csproj")]
    [Arguments("MyProject.vbproj")]
    [Arguments("MyProject.fsproj")]
    [Arguments("path/to/MyProject.CSPROJ")]
    public async Task CanHandle_SdkProjectExtensions_ReturnsTrue(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsTrue();
    }

    [Test]
    [Arguments("packages.config")]
    [Arguments("Directory.Packages.props")]
    [Arguments("package.json")]
    [Arguments("MyProject.csproj.user")]
    public async Task CanHandle_OtherFiles_ReturnsFalse(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_PackageReferenceWithVersionAttribute_ReturnsIntegration()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "src/App.csproj", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        var pkg = result.Integrations[0];
        await Assert.That(pkg.Identifier).IsEqualTo("FluentValidation");
        await Assert.That(pkg.Version).IsEqualTo("12.1.1");
        await Assert.That(pkg.Ecosystem).IsEqualTo("nuget");
        await Assert.That(pkg.SourceFilePath).IsEqualTo("src/App.csproj");
        await Assert.That(pkg.SourceUrl).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task DiscoverAsync_PackageReferenceWithChildVersionElement_ReturnsIntegration()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Newtonsoft.Json">
                  <Version>13.0.3</Version>
                </PackageReference>
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsEqualTo("13.0.3");
    }

    [Test]
    public async Task DiscoverAsync_PackageReferenceUpdate_IsIncluded()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Update="System.Text.Json" Version="9.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("System.Text.Json");
    }

    [Test]
    public async Task DiscoverAsync_MultiplePackages_ReturnsAll()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="PackageA" Version="1.0.0" />
                <PackageReference Include="PackageB" Version="2.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(2);
    }

    [Test]
    public async Task DiscoverAsync_SingleTargetFramework_PackageVersionReturned()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations[0].Version).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task DiscoverAsync_MultipleTargetFrameworks_ReturnsPackages()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
    }

    [Test]
    public async Task DiscoverAsync_MinInclusiveRange_ResolvesToTheFloor()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="[9.0,)" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsEqualTo("9.0.0");
    }

    [Test]
    public async Task DiscoverAsync_SingleTargetFramework_StampsNuGetTfmMetadata()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        var expected = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0") } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_MultipleTargetFrameworks_StampsAllTfmsInDeclarationOrder()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        var expected = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net8.0", "net10.0") } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_TargetFrameworksWithSpaces_StampsTheTrimmedTfms()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks> net8.0; net10.0 </TargetFrameworks>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        var expected = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net8.0", "net10.0") } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyTargetFrameworkElement_FallsThroughToTargetFrameworks()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework></TargetFramework>
                <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        var expected = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net8.0", "net10.0") } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_UnexpandedMsBuildExpressionTfm_IsSkipped()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>$(DefaultTargetFramework)</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations[0].Metadata).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_ConditionalTargetFramework_DoesNotTruncateTargetFrameworks()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>net48;net8.0</TargetFrameworks>
                <TargetFramework Condition="'$(OS)' == 'Windows_NT'">net8.0-windows</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        var expected = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net48", "net8.0") } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_NoTargetFramework_MetadataIsNull()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="SomePackage" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.Integrations[0].Metadata).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_MalformedXml_ReturnsEmptyAndSaysTheParseFailed()
    {
        var result = await Discoverer.DiscoverAsync("<<not valid xml>>", "App.csproj", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyFile_ReturnsEmpty()
    {
        var result = await Discoverer.DiscoverAsync(string.Empty, "App.csproj", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_NoPackages_ReturnsEmptyWithSupported()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "App.csproj", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_ReferenceWithNoId_SkipsJustThatReference()
    {
        var xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Remove="Old.Lib" />
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "src/App.csproj", CancellationToken.None);

        await Assert.That(result.ParseFailed).IsFalse();
        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["FluentValidation"]).Because("a PackageReference with Remove names no package");
    }
}
