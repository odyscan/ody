using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using DiscoveryResult = Odyssey.Abstractions.Discovery.DiscoveryResult;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class PackageLockDiscovererTests
{
    private static PackageLockDiscoverer CreateDiscoverer() =>
        new(NullLogger<PackageLockDiscoverer>.Instance);

    [Test]
    [Arguments("package-lock.json", true)]
    [Arguments("PACKAGE-LOCK.JSON", true)]
    [Arguments("subdir/package-lock.json", true)]
    [Arguments("package.json", false)]
    [Arguments("yarn.lock", false)]
    [Arguments("pnpm-lock.yaml", false)]
    public async Task CanHandle_ReturnsExpected(string filePath, bool expected)
    {
        var discoverer = CreateDiscoverer();
        await Assert.That(discoverer.CanHandle(filePath)).IsEqualTo(expected);
    }

    [Test]
    public async Task DiscoverAsync_V3Format_ReturnsResolvedVersions()
    {
        var content = """
            {
              "name": "my-app",
              "lockfileVersion": 3,
              "packages": {
                "": {
                  "name": "my-app",
                  "version": "1.0.0"
                },
                "node_modules/react": {
                  "version": "18.2.0",
                  "resolved": "https://registry.npmjs.org/react/-/react-18.2.0.tgz"
                },
                "node_modules/typescript": {
                  "version": "5.4.2",
                  "resolved": "https://registry.npmjs.org/typescript/-/typescript-5.4.2.tgz",
                  "dev": true
                }
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(2);

        var react = result.Integrations.Single(i => i.Identifier == "react");
        await Assert.That(react.Version).IsEqualTo("18.2.0");
        await Assert.That(react.Ecosystem).IsEqualTo("npm");

        var ts = result.Integrations.Single(i => i.Identifier == "typescript");
        await Assert.That(ts.Version).IsEqualTo("5.4.2");
    }

    [Test]
    public async Task DiscoverAsync_V2Format_ReturnsResolvedVersions()
    {
        var content = """
            {
              "name": "my-app",
              "lockfileVersion": 2,
              "packages": {
                "": {
                  "name": "my-app"
                },
                "node_modules/lodash": {
                  "version": "4.17.21"
                }
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("lodash");
        await Assert.That(result.Integrations[0].Version).IsEqualTo("4.17.21");
    }

    [Test]
    public async Task DiscoverAsync_RootPackageEntrySkipped()
    {
        var content = """
            {
              "lockfileVersion": 3,
              "packages": {
                "": { "name": "root" },
                "node_modules/express": { "version": "4.18.0" }
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("express");
    }

    [Test]
    public async Task DiscoverAsync_V3Format_StampsNpmLockFileTypeOnEveryRow()
    {
        var content = """
            {
              "lockfileVersion": 3,
              "packages": {
                "node_modules/react": { "version": "18.2.0" }
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await Assert.That(result.Integrations[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("npm");
    }

    [Test]
    public async Task DiscoverAsync_NoPackages_EmitsPresenceMarker()
    {
        var content = """{ "lockfileVersion": 3, "packages": {} }""";

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await AssertIsNpmPresenceMarker(result);
    }

    [Test]
    public async Task DiscoverAsync_DeeplyNestedJson_RefusesTheWholeDocument()
    {
        var content = $$"""
            {
              "lockfileVersion": 3,
              "packages": {
                "node_modules/react": { "version": "18.2.0" }
              },
              "hostile": {{HostileManifest.OverDeepBranch}}
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await AssertIsNpmPresenceMarker(result);
    }

    [Test]
    public async Task DiscoverAsync_MalformedJson_EmitsPresenceMarkerAndSaysTheParseFailed()
    {
        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync("{ not valid json", "package-lock.json", CancellationToken.None);

        await AssertIsNpmPresenceMarker(result);
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_EmptyContent_EmitsPresenceMarker()
    {
        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(string.Empty, "package-lock.json", CancellationToken.None);

        await AssertIsNpmPresenceMarker(result);
        await Assert.That(result.ParseFailed).IsFalse();
    }

    private static async Task AssertIsNpmPresenceMarker(DiscoveryResult result)
    {
        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo(string.Empty);
        await Assert.That(result.Integrations[0].Version).IsNull();
        await Assert.That(result.Integrations[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("npm");
    }

    [Test]
    public async Task DiscoverAsync_NestedWorkspacePath_ExtractsPackageName()
    {
        var content = """
            {
              "lockfileVersion": 3,
              "packages": {
                "": {},
                "node_modules/@scope/pkg": {
                  "version": "2.0.0"
                }
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("@scope/pkg");
    }

    [Test]
    public async Task DiscoverAsync_KeyEndingInNodeModules_IsSkipped()
    {
        var content = """
            {
              "lockfileVersion": 3,
              "packages": {
                "node_modules/": { "version": "1.0.0" },
                "node_modules/react": { "version": "18.2.0" }
              }
            }
            """;

        var result = await CreateDiscoverer().DiscoverAsync(content, "package-lock.json", CancellationToken.None);

        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["react"]);
    }

    [Test]
    public async Task DiscoverAsync_SetsSourceFilePath()
    {
        var content = """
            {
              "lockfileVersion": 3,
              "packages": {
                "node_modules/react": { "version": "18.2.0" }
              }
            }
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "apps/web/package-lock.json", CancellationToken.None);

        await Assert.That(result.Integrations[0].SourceFilePath).IsEqualTo("apps/web/package-lock.json");
    }
}
