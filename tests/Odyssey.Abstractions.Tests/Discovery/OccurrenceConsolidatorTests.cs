using System.Text.Json.Nodes;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class OccurrenceConsolidatorTests
{
    private static DiscoveredIntegration Decl(
        string name, string ecosystem, string? resolved, string manifest,
        string? constraint = null, bool isFrozen = false, JsonObject? metadata = null) =>
        new(name, resolved, ecosystem, string.Empty, manifest, constraint, isFrozen, metadata);

    private static DiscoveredIntegration Snap(string name, string ecosystem, string? version, string manifest) =>
        new(name, version, ecosystem, string.Empty, manifest);

    private static IReadOnlyList<ConsolidatedIntegration> Consolidate(
        IReadOnlyList<DiscoveredIntegration> declarations, IReadOnlyList<DiscoveredIntegration> snapshots) =>
        OccurrenceConsolidator.Consolidate(declarations, snapshots, StringComparer.Ordinal);

    [Test]
    public async Task Consolidate_BareNuGetFloor_ResolvesToFloorWithSingleOccurrence()
    {
        var result = Consolidate(
            [Decl("FluentValidation", "nuget", "11.0.0", "src/App.csproj")],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        var integration = result[0];
        await Assert.That(integration.Ecosystem).IsEqualTo("nuget");
        await Assert.That(integration.Identifier).IsEqualTo("FluentValidation");
        await Assert.That(integration.ResolvedVersion).IsEqualTo("11.0.0");
        await Assert.That(integration.Occurrences).Count().IsEqualTo(1);
        await Assert.That(integration.Occurrences[0].ManifestPath).IsEqualTo("src/App.csproj");
    }

    [Test]
    public async Task Consolidate_ExactVersion_OutranksLockFile()
    {
        var result = Consolidate(
            [Decl("Pkg", "nuget", "1.2.3", "src/App.csproj", constraint: "[1.2.3]", isFrozen: true)],
            [Snap("Pkg", "nuget", "9.9.9", "packages.lock.json")]);

        await Assert.That(result[0].ResolvedVersion).IsEqualTo("1.2.3");
    }

    [Test]
    public async Task Consolidate_NamesEachLockFileThatResolvesThePackage()
    {
        var result = Consolidate(
            [Decl("Pkg", "nuget", "1.2.3", "src/App.csproj")],
            [
                Snap("Pkg", "nuget", "1.2.3", "b/packages.lock.json"),
                Snap("Pkg", "nuget", "1.0.0", "a/packages.lock.json"),
                Snap("Other", "nuget", "1.0.0", "c/packages.lock.json"),
            ]);

        await Assert.That(result[0].LockFiles).IsEquivalentTo(["a/packages.lock.json", "b/packages.lock.json"]);
    }

    [Test]
    public async Task Consolidate_LockFile_OutranksFloor()
    {
        var result = Consolidate(
            [Decl("react", "npm", null, "package.json", constraint: "^18.2.0")],
            [Snap("react", "npm", "18.3.1", "package-lock.json")]);

        await Assert.That(result[0].ResolvedVersion).IsEqualTo("18.3.1")
            .Because("an npm caret in a manifest has no offline-resolved version; the lock supplies it");
        await Assert.That(result[0].Occurrences[0].Constraint).IsEqualTo("^18.2.0");
    }

    [Test]
    public async Task Consolidate_LockFile_OutranksAFloorThatIsPresent()
    {
        var result = Consolidate(
            [Decl("Serilog", "nuget", "1.0.0", "src/App.csproj")],
            [Snap("Serilog", "nuget", "1.5.0", "packages.lock.json")]);

        await Assert.That(result[0].ResolvedVersion).IsEqualTo("1.5.0");
    }

    [Test]
    public async Task Consolidate_LockRowWithNoVersion_DoesNotHideALaterRowThatHasOne()
    {
        var result = Consolidate(
            [Decl("react", "npm", null, "package.json", constraint: "^18.0.0")],
            [
                Snap("react", "npm", null, "package-lock.json"),
                Snap("react", "npm", "18.3.1", "package-lock.json"),
            ]);

        await Assert.That(result[0].ResolvedVersion).IsEqualTo("18.3.1");
    }

    [Test]
    public async Task Consolidate_RangeWithNoLock_StaysUnresolvedButTracked()
    {
        var result = Consolidate(
            [Decl("react", "npm", null, "package.json", constraint: "^18.2.0")],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].ResolvedVersion).IsNull();
    }

    [Test]
    public async Task Consolidate_SamePackageInTwoManifests_IsOneIntegrationWithTwoOccurrences()
    {
        var result = Consolidate(
            [
                Decl("Serilog", "nuget", "4.0.0", "src/A/A.csproj"),
                Decl("Serilog", "nuget", "4.0.0", "src/B/B.csproj"),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Occurrences).Count().IsEqualTo(2);
        await Assert.That(result[0].Occurrences[0].ManifestPath).IsEqualTo("src/A/A.csproj");
        await Assert.That(result[0].Occurrences[1].ManifestPath).IsEqualTo("src/B/B.csproj");
    }

    [Test]
    public async Task Consolidate_CentralPackageManagement_TracksVersionFromPropsThroughVersionlessReference()
    {
        var result = Consolidate(
            [
                Decl("Polly", "nuget", null, "src/App.csproj"),
                Decl("Polly", "nuget", "8.4.1", "Directory.Packages.props"),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].ResolvedVersion).IsEqualTo("8.4.1");
        await Assert.That(result[0].Occurrences).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Consolidate_VersionlessReferenceSortedBeforeThePropsFile_StillTakesThePropsVersion()
    {
        var result = Consolidate(
            [
                Decl("Polly", "nuget", null, "App.csproj"),
                Decl("Polly", "nuget", "8.4.1", "Directory.Packages.props"),
            ],
            []);

        await Assert.That(result[0].ResolvedVersion).IsEqualTo("8.4.1")
            .Because("the version-less reference sorts first, so the floor must skip it rather than take the first row");
    }

    [Test]
    public async Task Consolidate_UnreferencedCentralVersion_IsStillTracked()
    {
        var result = Consolidate(
            [Decl("Unused", "nuget", "1.0.0", "Directory.Packages.props")],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].ResolvedVersion).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task Consolidate_TransitiveOnlyInLock_IsNotTracked()
    {
        var result = Consolidate(
            [Decl("react", "npm", null, "package.json", constraint: "^18.0.0")],
            [
                Snap("react", "npm", "18.3.1", "package-lock.json"),
                Snap("scheduler", "npm", "0.23.0", "package-lock.json"),
            ]);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Identifier).IsEqualTo("react");
    }

    [Test]
    public async Task Consolidate_SameNameDifferentEcosystems_AreSeparateIntegrations()
    {
        var result = Consolidate(
            [
                Decl("shared", "nuget", "1.0.0", "App.csproj"),
                Decl("shared", "npm", "2.0.0", "package.json", isFrozen: true),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(2);
        await Assert.That(result.Select(r => r.Ecosystem)).Contains("nuget");
        await Assert.That(result.Select(r => r.Ecosystem)).Contains("npm");
    }

    [Test]
    public async Task Consolidate_OrdersByEcosystemThenName()
    {
        var result = Consolidate(
            [
                Decl("Zebra", "nuget", "1.0.0", "App.csproj"),
                Decl("Alpha", "nuget", "1.0.0", "App.csproj"),
                Decl("beta", "npm", "1.0.0", "package.json", isFrozen: true),
            ],
            []);

        await Assert.That(result[0].Ecosystem + "/" + result[0].Identifier).IsEqualTo("npm/beta");
        await Assert.That(result[1].Ecosystem + "/" + result[1].Identifier).IsEqualTo("nuget/Alpha");
        await Assert.That(result[2].Ecosystem + "/" + result[2].Identifier).IsEqualTo("nuget/Zebra");
    }

    [Test]
    public async Task Consolidate_NoInput_ReturnsEmpty()
    {
        var result = Consolidate([], []);

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task Consolidate_ByteIdenticalDuplicateOccurrences_AreCollapsed()
    {
        var result = Consolidate(
            [
                Decl("lodash", "npm", "4.17.21", "packages/web/package.json", isFrozen: true),
                Decl("lodash", "npm", "4.17.21", "packages/web/package.json", isFrozen: true),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Occurrences).Count().IsEqualTo(1)
            .Because("a manifest can reach a discoverer twice, e.g. from a workspace walk and from the engine's own walk");
        await Assert.That(result[0].Occurrences[0].ManifestPath).IsEqualTo("packages/web/package.json");
    }

    [Test]
    public async Task Consolidate_SameManifestDifferentVersions_KeepsBothOccurrences()
    {
        var result = Consolidate(
            [
                Decl("Newtonsoft.Json", "nuget", "12.0.3", "src/App.csproj", constraint: "[12.0.3]", isFrozen: true),
                Decl("Newtonsoft.Json", "nuget", "13.0.3", "src/App.csproj", constraint: "[13.0.3]", isFrozen: true),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Occurrences).Count().IsEqualTo(2)
            .Because("a multi-targeted .csproj can pin one package at different versions with conditional references");
    }

    [Test]
    public async Task Consolidate_DeclarationMetadata_IsDeepClonedOntoTheOccurrence()
    {
        var bag = new JsonObject
        {
            ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0", "net9.0") }
        };

        var result = Consolidate(
            [Decl("Serilog", "nuget", "4.0.0", "src/App.csproj", metadata: bag)],
            []);

        var occurrence = result[0].Occurrences[0];
        await Assert.That(occurrence.Metadata).IsNotNull();
        await Assert.That(ReferenceEquals(occurrence.Metadata, bag)).IsFalse();
        await Assert.That(JsonNode.DeepEquals(occurrence.Metadata, bag)).IsTrue();
    }

    [Test]
    public async Task Consolidate_NoDeclarationMetadata_OccurrenceMetadataIsNull()
    {
        var result = Consolidate(
            [Decl("Serilog", "nuget", "4.0.0", "src/App.csproj")],
            []);

        await Assert.That(result[0].Occurrences[0].Metadata).IsNull();
    }

    [Test]
    public async Task Consolidate_ByteIdenticalDuplicatesWithMetadata_AreStillCollapsed()
    {
        var result = Consolidate(
            [
                Decl("lodash", "npm", "4.17.21", "packages/web/package.json", isFrozen: true,
                    metadata: new JsonObject { ["npm"] = new JsonObject { ["section"] = "dependencies" } }),
                Decl("lodash", "npm", "4.17.21", "packages/web/package.json", isFrozen: true,
                    metadata: new JsonObject { ["npm"] = new JsonObject { ["section"] = "dependencies" } }),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Occurrences).Count().IsEqualTo(1)
            .Because("the metadata bag compares by reference, so the dedup must ignore it");
        await Assert.That(result[0].Occurrences[0].Metadata).IsNotNull();
    }

    [Test]
    public async Task Consolidate_SameManifestDifferentVersionsWithMetadata_KeepsBothOccurrences()
    {
        var result = Consolidate(
            [
                Decl("Newtonsoft.Json", "nuget", "12.0.3", "src/App.csproj", constraint: "[12.0.3]", isFrozen: true,
                    metadata: new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net48") } }),
                Decl("Newtonsoft.Json", "nuget", "13.0.3", "src/App.csproj", constraint: "[13.0.3]", isFrozen: true,
                    metadata: new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0") } }),
            ],
            []);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Occurrences).Count().IsEqualTo(2);
    }
}
