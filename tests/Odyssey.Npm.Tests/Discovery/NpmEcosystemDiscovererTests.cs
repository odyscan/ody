using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmEcosystemDiscovererTests
{
    private static NpmEcosystemDiscoverer CreateDiscoverer()
    {
        IProjectFileDiscoverer[] discoverers =
        [
            new PackageJsonDiscoverer(NullLogger<PackageJsonDiscoverer>.Instance),
            new PackageLockDiscoverer(NullLogger<PackageLockDiscoverer>.Instance),
            new YarnLockDiscoverer(NullLogger<YarnLockDiscoverer>.Instance),
            new PnpmLockDiscoverer(NullLogger<PnpmLockDiscoverer>.Instance),
            new NodeVersionContextDiscoverer(),
        ];
        return new NpmEcosystemDiscoverer(discoverers, NullLogger<NpmEcosystemDiscoverer>.Instance);
    }

    private static async Task<IReadOnlyList<ConsolidatedIntegration>> DiscoverAsync(
        IReadOnlyDictionary<string, string> files)
    {
        var provider = new FakeDiscoveryFileProvider(files);
        return (await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None)).Integrations;
    }

    private static bool HasNpmKey(JsonObject? bag, string key) =>
        bag?[NpmEcosystem.Key] is JsonObject npm && npm.ContainsKey(key);

    [Test]
    public async Task DiscoverAsync_PackageJsonDeclaration_ProducesNpmIntegration()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result).Count().IsEqualTo(1);
        var react = result[0];
        await Assert.That(react.Ecosystem).IsEqualTo("npm");
        await Assert.That(react.Identifier).IsEqualTo("react");
        await Assert.That(react.Occurrences[0].ManifestPath).IsEqualTo("package.json");
    }

    [Test]
    public async Task DiscoverAsync_DiscoversWorkspacePackageJsonUnderPackagesDirectory()
    {
        var files = new Dictionary<string, string>
        {
            ["packages/web/package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Identifier).IsEqualTo("react");
        await Assert.That(result[0].Occurrences[0].ManifestPath).IsEqualTo("packages/web/package.json");
    }

    [Test]
    public async Task DiscoverAsync_LockSnapshotResolvesCaretRange()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """,
            ["package-lock.json"] = """
                {
                  "name": "app",
                  "lockfileVersion": 3,
                  "packages": {
                    "node_modules/react": { "version": "18.2.0" }
                  }
                }
                """
        };

        var result = await DiscoverAsync(files);

        var react = result.Single(i => i.Identifier == "react");
        await Assert.That(react.ResolvedVersion).IsEqualTo("18.2.0");
    }

    [Test]
    public async Task DiscoverAsync_WorkspaceRootAndMembers_YieldsOneOccurrencePerManifest()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                {
                  "workspaces": ["packages/*"],
                  "dependencies": { "react": "18.2.0" }
                }
                """,
            ["packages/web/package.json"] = """
                { "dependencies": { "lodash": "4.17.21" } }
                """
        };

        var result = await DiscoverAsync(files);

        var lodash = result.Single(i => i.Identifier == "lodash");
        await Assert.That(lodash.Occurrences).Count().IsEqualTo(1).Because("walking workspace members too would record each member dependency twice");
        await Assert.That(lodash.Occurrences[0].ManifestPath).IsEqualTo("packages/web/package.json");

        var react = result.Single(i => i.Identifier == "react");
        await Assert.That(react.Occurrences).Count().IsEqualTo(1);
        await Assert.That(react.Occurrences[0].ManifestPath).IsEqualTo("package.json");
    }

    [Test]
    public async Task DiscoverAsync_PackageLockPresent_StampsNpmLockFileType()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """,
            ["package-lock.json"] = """
                {
                  "name": "app",
                  "lockfileVersion": 3,
                  "packages": {
                    "node_modules/react": { "version": "18.2.0" }
                  }
                }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("npm");
    }

    [Test]
    public async Task DiscoverAsync_YarnLockPresent_StampsYarnLockFileType()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """,
            ["yarn.lock"] = """
                react@^18.2.0:
                  version "18.2.0"
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("yarn");
    }

    [Test]
    public async Task DiscoverAsync_PnpmLockPresent_StampsPnpmLockFileType()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """,
            ["pnpm-lock.yaml"] = """
                lockfileVersion: '9.0'
                importers:
                  .:
                    dependencies:
                      react:
                        specifier: ^18.2.0
                        version: 18.2.0
                packages:
                  react@18.2.0:
                    resolution: {integrity: sha512-abc}
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("pnpm");
    }

    [Test]
    public async Task DiscoverAsync_NoLockFile_StampsNoLockFileType()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result[0].Metadata).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_CorruptLockBesideValidRivalLock_AbstainsFromStamping()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """,
            ["package-lock.json"] = "{ not valid json",
            ["yarn.lock"] = """
                react@^18.2.0:
                  version "18.2.0"
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result[0].Metadata).IsNull().Because("the corrupt npm lock still names npm, so the stale yarn lock alone does not decide");
    }

    [Test]
    public async Task DiscoverAsync_WorkspaceOnlyYarnLock_StampsYarnFromMarker()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "^18.2.0" } }
                """,
            ["yarn.lock"] = """
                my-workspace-pkg@workspace:^:
                  version "0.0.0-use.local"
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result[0].Metadata!["npm"]!["lockFileType"]!.GetValue<string>()).IsEqualTo("yarn").Because("a workspace-only yarn.lock has no rows, but its marker still names yarn");
    }

    [Test]
    public async Task DiscoverAsync_SectionMetadata_SurvivesConsolidationOntoTheOccurrence()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "devDependencies": { "typescript": "^5.0.0" } }
                """
        };

        var result = await DiscoverAsync(files);

        var occurrence = result[0].Occurrences[0];
        await Assert.That(occurrence.Metadata!["npm"]!["section"]!.GetValue<string>()).IsEqualTo("devDependencies");
    }

    [Test]
    public async Task DiscoverAsync_RootNvmrc_StampsNodeVersionOnRootOccurrence()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """,
            [".nvmrc"] = "20\n",
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "react").Occurrences[0];
        await Assert.That(NpmOccurrenceMetadata.ReadNodeVersion(occurrence.Metadata)).IsEqualTo("20");
    }

    [Test]
    public async Task DiscoverAsync_WorkspaceNvmrc_ResolvesNearestAncestorPerOccurrence()
    {
        var files = new Dictionary<string, string>
        {
            [".nvmrc"] = "18",
            ["package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """,
            ["packages/web/.nvmrc"] = "20",
            ["packages/web/package.json"] = """
                { "dependencies": { "lodash": "4.17.21" } }
                """,
        };

        var result = await DiscoverAsync(files);

        var react = result.Single(i => i.Identifier == "react").Occurrences[0];
        var lodash = result.Single(i => i.Identifier == "lodash").Occurrences[0];
        await Assert.That(NpmOccurrenceMetadata.ReadNodeVersion(react.Metadata)).IsEqualTo("18");
        await Assert.That(NpmOccurrenceMetadata.ReadNodeVersion(lodash.Metadata)).IsEqualTo("20");
    }

    [Test]
    public async Task DiscoverAsync_NvmrcAndNodeVersionInSameDirectory_PrefersNvmrc()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """,
            [".nvmrc"] = "20",
            [".node-version"] = "18",
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "react").Occurrences[0];
        await Assert.That(NpmOccurrenceMetadata.ReadNodeVersion(occurrence.Metadata)).IsEqualTo("20");
    }

    [Test]
    public async Task DiscoverAsync_NodeVersionFileOnly_StampsItsValue()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """,
            [".node-version"] = "18",
        };

        var result = await DiscoverAsync(files);

        var occurrence = result.Single(i => i.Identifier == "react").Occurrences[0];
        await Assert.That(NpmOccurrenceMetadata.ReadNodeVersion(occurrence.Metadata)).IsEqualTo("18");
    }

    [Test]
    public async Task DiscoverAsync_NvmrcInUnrelatedDirectory_LeavesOccurrenceUnstamped()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "react": "18.2.0" } }
                """,
            ["packages/api/.nvmrc"] = "20",
        };

        var result = await DiscoverAsync(files);

        var integration = result.Single(i => i.Identifier == "react");
        var occurrence = integration.Occurrences[0];
        await Assert.That(NpmOccurrenceMetadata.ReadNodeVersion(occurrence.Metadata)).IsNull().Because("the .nvmrc is in a sibling subtree, so the root occurrence has no ancestor value");
        await Assert.That(HasNpmKey(occurrence.Metadata, "nodeVersion")).IsFalse().Because("ReadNodeVersion is null for a key set to null too, so check the key is absent");
        await Assert.That(HasNpmKey(integration.Metadata, "lockFileType")).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_NodeVersionPreservesExistingSectionMetadata()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "devDependencies": { "typescript": "^5.0.0" } }
                """,
            [".nvmrc"] = "20",
        };

        var result = await DiscoverAsync(files);

        var occurrence = result[0].Occurrences[0];
        await Assert.That(occurrence.Metadata!["npm"]!["section"]!.GetValue<string>()).IsEqualTo("devDependencies").Because("stamping nodeVersion onto the occurrence must not drop the section bag a discoverer set");
        await Assert.That(occurrence.Metadata!["npm"]!["nodeVersion"]!.GetValue<string>()).IsEqualTo("20");
    }

    [Test]
    public async Task DiscoverAsync_LockFileAlone_ProducesNoTrackedIntegration()
    {
        var files = new Dictionary<string, string>
        {
            ["package-lock.json"] = """
                {
                  "name": "app",
                  "lockfileVersion": 3,
                  "packages": {
                    "node_modules/react": { "version": "18.2.0" }
                  }
                }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_NamesThatDifferOnlyInLetterCase_AreSeparatePackages()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "JSONStream": "^1.0.0", "jsonstream": "^1.0.0" } }
                """,
            ["package-lock.json"] = """
                {
                  "lockfileVersion": 3,
                  "packages": {
                    "node_modules/JSONStream": { "version": "1.3.5" },
                    "node_modules/jsonstream": { "version": "1.0.3" }
                  }
                }
                """
        };

        var result = await DiscoverAsync(files);

        await Assert.That(result.Select(i => $"{i.Identifier} {i.ResolvedVersion}"))
            .IsEquivalentTo(["JSONStream 1.3.5", "jsonstream 1.0.3"])
            .Because("some old npm packages have capital letters, so npm names are case-sensitive");
    }

    [Test]
    public async Task DiscoverAsync_TransitivePackageNamedLikeADirectOneInAnotherLetterCase_IsListed()
    {
        var files = new Dictionary<string, string>
        {
            ["package.json"] = """
                { "dependencies": { "JSONStream": "1.0.3" } }
                """,
            ["package-lock.json"] = """
                {
                  "lockfileVersion": 3,
                  "packages": {
                    "node_modules/JSONStream": { "version": "1.0.3" },
                    "node_modules/jsonstream": { "version": "1.0.3" }
                  }
                }
                """
        };

        var result = await CreateDiscoverer().DiscoverAsync(
            [.. files.Keys], new FakeDiscoveryFileProvider(files), CancellationToken.None);

        await Assert.That(result.TransitivePackages.Select(p => p.Identifier)).IsEquivalentTo(["jsonstream"])
            .Because("they are two npm packages, and a hidden one gets no advisory check");
    }
}
