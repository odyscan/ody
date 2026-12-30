using Odyssey.Abstractions.Discovery;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class TransitivePackagesTests
{
    private static ConsolidatedIntegration Integration(string ecosystem, string identifier, string? resolved) =>
        new(ecosystem, identifier, resolved, []);

    private static DiscoveredIntegration Snap(string name, string ecosystem, string? version, string lockFile) =>
        new(name, version, ecosystem, string.Empty, lockFile);

    private static IReadOnlyList<TransitivePackage> Of(
        IReadOnlyList<ConsolidatedIntegration> integrations, IReadOnlyList<DiscoveredIntegration> snapshots) =>
        TransitivePackages.Of(integrations, snapshots, StringComparer.OrdinalIgnoreCase);

    [Test]
    public async Task Of_AResolvedPackageNoIntegrationCovers_IsTransitive()
    {
        var result = Of(
            [Integration("npm", "react", "18.3.1")],
            [Snap("react", "npm", "18.3.1", "package-lock.json"), Snap("minimist", "npm", "1.2.5", "package-lock.json")]);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Ecosystem).IsEqualTo("npm");
        await Assert.That(result[0].Identifier).IsEqualTo("minimist");
        await Assert.That(result[0].Version).IsEqualTo("1.2.5");
        await Assert.That(result[0].LockFiles).IsEquivalentTo(["package-lock.json"]);
    }

    [Test]
    public async Task Of_ADeclaredPackageResolvedAtASecondVersion_IsTransitive()
    {
        var result = Of(
            [Integration("npm", "lodash", "4.17.21")],
            [Snap("lodash", "npm", "4.17.21", "a/package-lock.json"), Snap("lodash", "npm", "4.17.15", "b/package-lock.json")]);

        await Assert.That(result.Select(p => p.Version)).IsEquivalentTo(["4.17.15"])
            .Because("one app declares lodash 4.17.21, and another app's lock pulls 4.17.15 through a dependency");
    }

    [Test]
    public async Task Of_ThePairInSeveralLockFiles_IsOnePackageNamingEach()
    {
        var result = Of(
            [],
            [Snap("minimist", "npm", "1.2.5", "b/package-lock.json"), Snap("minimist", "npm", "1.2.5", "a/package-lock.json")]);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].LockFiles).IsEquivalentTo(["a/package-lock.json", "b/package-lock.json"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Of_NuGetCasing_DoesNotMakeACoveredPairTransitive()
    {
        var result = Of(
            [Integration("nuget", "newtonsoft.json", "13.0.1-Beta")],
            [Snap("Newtonsoft.Json", "nuget", "13.0.1-beta", "packages.lock.json")]);

        await Assert.That(result).IsEmpty()
            .Because("NuGet ids and versions are case-insensitive: a lock may spell the id the registry's way");
    }

    [Test]
    public async Task Of_ARowWithoutAVersion_IsSkipped()
    {
        var result = Of(
            [],
            [Snap(string.Empty, "npm", null, "package-lock.json"), Snap("MyLib", "nuget", null, "packages.lock.json")]);

        await Assert.That(result).IsEmpty()
            .Because("npm's lock-presence marker has an empty id and no version; a NuGet project reference has no version");
    }

    [Test]
    public async Task Of_IsOrderedByEcosystemIdentifierAndVersion()
    {
        var result = Of(
            [],
            [
                Snap("b", "npm", "1.0.0", "package-lock.json"),
                Snap("a", "npm", "2.0.0", "package-lock.json"),
                Snap("a", "npm", "1.0.0", "package-lock.json"),
                Snap("A", "nuget", "1.0.0", "packages.lock.json"),
            ]);

        await Assert.That(result.Select(p => $"{p.Ecosystem}/{p.Identifier}@{p.Version}"))
            .IsEquivalentTo(["npm/a@1.0.0", "npm/a@2.0.0", "npm/b@1.0.0", "nuget/A@1.0.0"], CollectionOrdering.Matching);
    }
}
