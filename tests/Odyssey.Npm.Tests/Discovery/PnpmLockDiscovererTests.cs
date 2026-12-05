using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using DiscoveryResult = Odyssey.Abstractions.Discovery.DiscoveryResult;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class PnpmLockDiscovererTests
{
    private static PnpmLockDiscoverer CreateDiscoverer() =>
        new(NullLogger<PnpmLockDiscoverer>.Instance);

    [Test]
    [Arguments("pnpm-lock.yaml", true)]
    [Arguments("PNPM-LOCK.YAML", true)]
    [Arguments("subdir/pnpm-lock.yaml", true)]
    [Arguments("package-lock.json", false)]
    [Arguments("yarn.lock", false)]
    [Arguments("package.json", false)]
    public async Task CanHandle_ReturnsExpected(string filePath, bool expected)
    {
        var discoverer = CreateDiscoverer();
        await Assert.That(discoverer.CanHandle(filePath)).IsEqualTo(expected);
    }

    [Test]
    public async Task DiscoverAsync_ParsesResolvedVersions()
    {
        var content = """
            lockfileVersion: '9.0'

            settings:
              autoInstallPeers: true

            packages:
              react@18.2.0:
                resolution: {integrity: sha512-abc}
              typescript@5.4.2:
                resolution: {integrity: sha512-def}
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(2);

        var react = result.Integrations.Single(i => i.Identifier == "react");
        await Assert.That(react.Version).IsEqualTo("18.2.0");
        await Assert.That(react.Ecosystem).IsEqualTo("npm");

        var ts = result.Integrations.Single(i => i.Identifier == "typescript");
        await Assert.That(ts.Version).IsEqualTo("5.4.2");
    }

    [Test]
    public async Task DiscoverAsync_ScopedPackage_Parsed()
    {
        var content = """
            lockfileVersion: '9.0'

            packages:
              '@babel/core@7.24.0':
                resolution: {integrity: sha512-abc}
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo("@babel/core");
        await Assert.That(result.Integrations[0].Version).IsEqualTo("7.24.0");
    }

    [Test]
    public async Task DiscoverAsync_StampsPnpmLockFileTypeOnEveryRow()
    {
        var content = """
            lockfileVersion: '9.0'

            packages:
              react@18.2.0:
                resolution: {integrity: sha512-abc}
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.Integrations[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("pnpm");
    }

    [Test]
    public async Task DiscoverAsync_NoPackagesSection_EmitsPresenceMarker()
    {
        var content = """
            lockfileVersion: '9.0'
            settings:
              autoInstallPeers: true
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await AssertIsPnpmPresenceMarker(result);
    }

    [Test]
    public async Task DiscoverAsync_EmptyContent_EmitsPresenceMarker()
    {
        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(string.Empty, "pnpm-lock.yaml", CancellationToken.None);

        await AssertIsPnpmPresenceMarker(result);
    }

    [Test]
    public async Task DiscoverAsync_MalformedYaml_EmitsPresenceMarkerAndSaysTheParseFailed()
    {
        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(": invalid: yaml: [[[", "pnpm-lock.yaml", CancellationToken.None);

        await AssertIsPnpmPresenceMarker(result);
        await Assert.That(result.ParseFailed).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_DeeplyNestedYaml_RefusesTheWholeDocument()
    {
        var content = $$"""
            lockfileVersion: '9.0'

            packages:
              react@18.2.0:
                resolution: {integrity: sha512-abc}
              hostile@1.0.0:
                resolution: {{HostileManifest.OverDeepBranch}}
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await AssertIsPnpmPresenceMarker(result);
    }

    private static async Task AssertIsPnpmPresenceMarker(DiscoveryResult result)
    {
        await Assert.That(result.IsSupported).IsTrue();
        await Assert.That(result.Integrations).Count().IsEqualTo(1);
        await Assert.That(result.Integrations[0].Identifier).IsEqualTo(string.Empty);
        await Assert.That(result.Integrations[0].Version).IsNull();
        await Assert.That(result.Integrations[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("pnpm");
    }

    [Test]
    public async Task DiscoverAsync_PeerDependencySuffix_StrippedFromVersion()
    {
        var content = """
            lockfileVersion: '9.0'

            packages:
              react-dom@19.1.0(react@19.1.0):
                resolution: {integrity: sha512-abc}
              '@testing-library/react@16.0.0(@testing-library/dom@10.0.0)(react-dom@19.1.0(react@19.1.0))(react@19.1.0)':
                resolution: {integrity: sha512-def}
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.Integrations).Count().IsEqualTo(2);

        var reactDom = result.Integrations.Single(i => i.Identifier == "react-dom");
        await Assert.That(reactDom.Version).IsEqualTo("19.1.0");

        var testingLibrary = result.Integrations.Single(i => i.Identifier == "@testing-library/react");
        await Assert.That(testingLibrary.Version).IsEqualTo("16.0.0");
    }

    [Test]
    public async Task DiscoverAsync_LockfileV6SlashPrefixedKeys_ParseToThePackageId()
    {
        var content = """
            lockfileVersion: '6.0'

            packages:
              /react@18.2.0:
                resolution: {integrity: sha512-abc}
              /@babel/core@7.24.0:
                resolution: {integrity: sha512-def}
            """;

        var result = await CreateDiscoverer().DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.Integrations.Select(i => $"{i.Identifier}@{i.Version}"))
            .IsEquivalentTo(["react@18.2.0", "@babel/core@7.24.0"]);
    }

    [Test]
    public async Task DiscoverAsync_ScopedKeyWithoutASlash_IsSkipped()
    {
        var content = """
            lockfileVersion: '9.0'

            packages:
              '@foo@1.0.0':
                resolution: {integrity: sha512-abc}
              react@18.2.0:
                resolution: {integrity: sha512-def}
            """;

        var result = await CreateDiscoverer().DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.Integrations.Select(i => i.Identifier)).IsEquivalentTo(["react"]);
    }

    [Test]
    [Arguments("'foo@'")]
    [Arguments("'foo@(react@19.0.0)'")]
    public async Task DiscoverAsync_KeyWithAnEmptyVersion_GivesANullVersion(string key)
    {
        var content = $$"""
            lockfileVersion: '9.0'

            packages:
              {{key}}:
                resolution: {integrity: sha512-abc}
            """;

        var result = await CreateDiscoverer().DiscoverAsync(content, "pnpm-lock.yaml", CancellationToken.None);

        var foo = result.Integrations.Single(i => i.Identifier == "foo");
        await Assert.That(foo.Version).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_SetsSourceFilePath()
    {
        var content = """
            lockfileVersion: '9.0'
            packages:
              lodash@4.17.21:
                resolution: {integrity: sha512-abc}
            """;

        var discoverer = CreateDiscoverer();
        var result = await discoverer.DiscoverAsync(content, "apps/api/pnpm-lock.yaml", CancellationToken.None);

        await Assert.That(result.Integrations[0].SourceFilePath).IsEqualTo("apps/api/pnpm-lock.yaml");
    }
}
