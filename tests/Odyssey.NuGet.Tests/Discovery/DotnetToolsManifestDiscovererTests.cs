using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class DotnetToolsManifestDiscovererTests
{
    private static readonly DotnetToolsManifestDiscoverer Discoverer =
        new(NullLogger<DotnetToolsManifestDiscoverer>.Instance);

    [Test]
    public async Task CanHandle_DotnetToolsJson_ReturnsTrue()
    {
        await Assert.That(Discoverer.CanHandle(".config/dotnet-tools.json")).IsTrue();
        await Assert.That(Discoverer.CanHandle("dotnet-tools.json")).IsTrue();
        await Assert.That(Discoverer.CanHandle("Dotnet-Tools.JSON")).IsTrue();
    }

    [Test]
    public async Task CanHandle_OtherJsonFiles_ReturnsFalse()
    {
        await Assert.That(Discoverer.CanHandle("package.json")).IsFalse();
        await Assert.That(Discoverer.CanHandle("appsettings.json")).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_TwoTools_EmitsOneIntegrationPerTool()
    {
        const string content = """
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": { "version": "9.0.0", "commands": ["dotnet-ef"] },
                "dotnet-format": { "version": "8.3.359304", "commands": ["dotnet-format"] }
              }
            }
            """;

        var result = await Discoverer.DiscoverAsync(content, ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(2);
        await Assert.That(result.Integrations.Any(i =>
            i.Identifier == "dotnet-ef" &&
            i.Version == "9.0.0" &&
            i.Ecosystem == "nuget" &&
            i.SourceFilePath == ".config/dotnet-tools.json")).IsTrue();
        await Assert.That(result.Integrations.Any(i =>
            i.Identifier == "dotnet-format" &&
            i.Version == "8.3.359304")).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyToolsObject_ReturnsSupportedAndEmpty()
    {
        const string content = """
            { "version": 1, "isRoot": true, "tools": {} }
            """;

        var result = await Discoverer.DiscoverAsync(content, ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_ToolEntryMissingVersion_EmitsIntegrationWithNullVersion()
    {
        const string content = """
            { "version": 1, "isRoot": true, "tools": { "tool-without-version": { "commands": ["x"] } } }
            """;

        var result = await Discoverer.DiscoverAsync(content, ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Version).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_DeeplyNestedJson_RefusesTheWholeDocument()
    {
        var content = $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": { "version": "9.0.0", "commands": ["dotnet-ef"] }
              },
              "hostile": {{HostileManifest.OverDeepBranch}}
            }
            """;

        var result = await Discoverer.DiscoverAsync(content, ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty().Because("skipping an unknown property still reads its tokens, so the depth cap applies; raising ManifestBounds.MaxDepth would bring back the readable dotnet-ef");
    }

    [Test]
    public async Task DiscoverAsync_MalformedJson_ReturnsEmptyAndSaysTheParseFailed()
    {
        var result = await Discoverer.DiscoverAsync("{ not valid json", ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_WhitespaceContent_ReturnsEmpty()
    {
        var result = await Discoverer.DiscoverAsync("   ", ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_ToolWithABlankId_SkipsJustThatTool()
    {
        const string content = """
            {
              "version": 1,
              "tools": {
                " ": { "version": "1.0.0" },
                "dotnet-ef": { "version": "9.0.0" }
              }
            }
            """;

        var result = await Discoverer.DiscoverAsync(content, ".config/dotnet-tools.json", CancellationToken.None);

        await Assert.That(result.ParseFailed).IsFalse();
        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["dotnet-ef"]);
    }
}
