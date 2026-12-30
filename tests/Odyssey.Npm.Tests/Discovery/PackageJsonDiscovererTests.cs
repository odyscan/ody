using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class PackageJsonDiscovererTests
{
    private static PackageJsonDiscoverer CreateDiscoverer() =>
        new(NullLogger<PackageJsonDiscoverer>.Instance);

    [Test]
    [Arguments("dependencies")]
    [Arguments("devDependencies")]
    [Arguments("peerDependencies")]
    [Arguments("optionalDependencies")]
    public async Task DiscoverAsync_StampsSectionMetadataPerDependencySection(string sectionKey)
    {
        var content = $$"""
            {
              "{{sectionKey}}": {
                "react": "^18.2.0"
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        var expected = new JsonObject { ["npm"] = new JsonObject { ["section"] = sectionKey } };
        await Assert.That(JsonNode.DeepEquals(result.Integrations[0].Metadata, expected)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PackageInTwoSections_KeepsFirstSeenSection()
    {
        var content = """
            {
              "dependencies": { "react": "^18.2.0" },
              "devDependencies": { "react": "^18.2.0" }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Metadata!["npm"]!["section"]!.GetValue<string>())
            .IsEqualTo("dependencies");
    }

    [Test]
    [Arguments("4.17.15", "4.17.21", "4.17.15,4.17.21")]
    [Arguments("^4.17.15", "4.17.21", "^4.17.15,4.17.21")]
    [Arguments("4.17.15", "4.17.15", "4.17.15")]
    [Arguments("4.17.15", ">=4", "4.17.15")]
    public async Task DiscoverAsync_PackageInTwoSections_KeepsEachExactVersion(string first, string second, string expected)
    {
        var content = $$"""
            {
              "devDependencies": { "lodash": "{{first}}" },
              "peerDependencies": { "lodash": "{{second}}" }
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(string.Join(',', result.Integrations.Select(i => i.Version ?? i.Constraint))).IsEqualTo(expected)
            .Because("a range beside an exact version names no version to check, and must not unfreeze the package");
    }

    [Test]
    [Arguments("package.json", true)]
    [Arguments("PACKAGE.JSON", true)]
    [Arguments("subdir/package.json", true)]
    [Arguments("package-lock.json", false)]
    [Arguments("yarn.lock", false)]
    [Arguments("pnpm-lock.yaml", false)]
    public async Task CanHandle_ReturnsExpected(string filePath, bool expected)
    {
        var discoverer = CreateDiscoverer();
        await Assert.That(discoverer.CanHandle(filePath)).IsEqualTo(expected);
    }

    [Test]
    public async Task DiscoverAsync_ParsesDependencies()
    {
        var content = """
            {
              "dependencies": {
                "react": "^18.2.0",
                "lodash": "^4.17.21"
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(2);

        var react = result.Integrations.Single(i => i.Identifier == "react");
        await Assert.That(react.Version).IsNull();
        await Assert.That(react.Constraint).IsEqualTo("^18.2.0");
        await Assert.That(react.IsFrozen).IsFalse();
        await Assert.That(react.Ecosystem).IsEqualTo("npm");
    }

    [Test]
    public async Task DiscoverAsync_ParsesDevDependencies()
    {
        var content = """
            {
              "devDependencies": {
                "typescript": "^5.0.0"
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("typescript");
        await Assert.That(result.Integrations[0].Version).IsNull();
        await Assert.That(result.Integrations[0].Constraint).IsEqualTo("^5.0.0");
    }

    [Test]
    public async Task DiscoverAsync_ParsesPeerDependencies()
    {
        var content = """
            {
              "peerDependencies": {
                "react": ">=16.8.0"
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("react");
    }

    [Test]
    public async Task DiscoverAsync_ParsesOptionalDependencies()
    {
        var content = """
            {
              "optionalDependencies": {
                "fsevents": "~2.3.2"
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("fsevents");
        await Assert.That(result.Integrations[0].Version).IsNull();
        await Assert.That(result.Integrations[0].Constraint).IsEqualTo("~2.3.2");
    }

    [Test]
    public async Task DiscoverAsync_ParsesAllFourDepTypes()
    {
        var content = """
            {
              "dependencies": { "react": "^18.0.0" },
              "devDependencies": { "typescript": "^5.0.0" },
              "peerDependencies": { "react-dom": "^18.0.0" },
              "optionalDependencies": { "fsevents": "~2.3.2" }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(4);
        var ids = result.Integrations.Select(i => i.Identifier).ToHashSet();
        await Assert.That(ids).Contains("react");
        await Assert.That(ids).Contains("typescript");
        await Assert.That(ids).Contains("react-dom");
        await Assert.That(ids).Contains("fsevents");
    }

    [Test]
    public async Task DiscoverAsync_DeduplicatesAcrossDepTypes()
    {
        var content = """
            {
              "dependencies": { "react": "^18.0.0" },
              "peerDependencies": { "react": ">=16.0.0" }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
    }

    [Test]
    public async Task DiscoverAsync_NoDependencySections_ReturnsEmpty()
    {
        var content = """{ "name": "my-app", "version": "1.0.0" }""";

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_DeeplyNestedJson_RefusesTheWholeDocument()
    {
        var content = $$"""
            {
              "dependencies": { "react": "^18.2.0" },
              "hostile": {{HostileManifest.OverDeepBranch}}
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty()
            .Because("raising ManifestBounds.MaxDepth would bring react back and fail this");
    }

    [Test]
    public async Task DiscoverAsync_MalformedJson_ReturnsEmptyAndSaysTheParseFailed()
    {
        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync("{ not valid json", "package.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyContent_ReturnsEmpty()
    {
        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(string.Empty, "package.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_WorkspacesField_IsIgnoredAndMembersComeFromEngineEnumeration()
    {
        var rootContent = """
            {
              "workspaces": ["packages/*"],
              "dependencies": { "react": "^18.0.0" }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(rootContent, "package.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("react");
    }

    [Test]
    public async Task DiscoverAsync_SetsSourceFilePath()
    {
        var content = """{ "dependencies": { "express": "^4.18.0" } }""";

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "apps/server/package.json", CancellationToken.None);

        await Assert.That(result.Integrations[0].SourceFilePath).IsEqualTo("apps/server/package.json");
    }
}
