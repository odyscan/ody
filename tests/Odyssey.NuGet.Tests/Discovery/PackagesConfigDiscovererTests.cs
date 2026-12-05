using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class PackagesConfigDiscovererTests
{
    private static readonly PackagesConfigDiscoverer Discoverer = new(NullLogger<PackagesConfigDiscoverer>.Instance);

    [Test]
    [Arguments("packages.config")]
    [Arguments("PACKAGES.CONFIG")]
    [Arguments("path/to/packages.config")]
    public async Task CanHandle_PackagesConfig_ReturnsTrue(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsTrue();
    }

    [Test]
    [Arguments("App.csproj")]
    [Arguments("Directory.Packages.props")]
    [Arguments("package.json")]
    public async Task CanHandle_OtherFiles_ReturnsFalse(string path)
    {
        await Assert.That(Discoverer.CanHandle(path)).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_SinglePackage_ReturnsIntegration()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="Newtonsoft.Json" version="13.0.3" targetFramework="net48" />
            </packages>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "packages.config", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        var pkg = result.Integrations[0];
        await Assert.That(pkg.Identifier).IsEqualTo("Newtonsoft.Json");
        await Assert.That(pkg.Version).IsEqualTo("13.0.3");
        await Assert.That(pkg.Ecosystem).IsEqualTo("nuget");
        await Assert.That(pkg.SourceFilePath).IsEqualTo("packages.config");
        await Assert.That(pkg.SourceUrl).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task DiscoverAsync_PackageWithTargetFramework_StampsTfmMetadataAsArrayOfOne()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="Newtonsoft.Json" version="13.0.3" targetFramework="net48" />
            </packages>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "packages.config", CancellationToken.None);

        var expected = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net48") } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithoutTargetFramework_MetadataIsNull()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="PackageA" version="1.0.0" />
            </packages>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "packages.config", CancellationToken.None);

        await Assert.That(result.Integrations[0].Metadata).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_MultiplePackages_ReturnsAll()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="PackageA" version="1.0.0" />
              <package id="PackageB" version="2.0.0" />
            </packages>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "packages.config", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(2);
    }

    [Test]
    public async Task DiscoverAsync_MissingVersion_VersionIsNull()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="SomePackage" />
            </packages>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "packages.config", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_MalformedXml_ReturnsEmptyAndSaysTheParseFailed()
    {
        var result = await Discoverer.DiscoverAsync("<<not xml>>", "packages.config", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyFile_ReturnsEmpty()
    {
        var result = await Discoverer.DiscoverAsync(string.Empty, "packages.config", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithNoId_SkipsJustThatPackage()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id=" " version="1.0.0" />
              <package id="Newtonsoft.Json" version="13.0.3" />
            </packages>
            """;

        var result = await Discoverer.DiscoverAsync(xml, "packages.config", CancellationToken.None);

        await Assert.That(result.ParseFailed).IsFalse();
        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["Newtonsoft.Json"]);
    }
}
