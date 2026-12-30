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
        IReadOnlyList<ConsolidatedIntegration> integrations,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        params IReadOnlyList<DiscoveredIntegration> declarations) =>
        TransitivePackages.Of(integrations, declarations, snapshots, StringComparer.OrdinalIgnoreCase);

    private static DiscoveredIntegration Decl(string name, string? version, string manifest, bool pinned = false) =>
        new(name, version, "nuget", string.Empty, manifest, IsFrozen: pinned);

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
        await Assert.That(result[0].Files).IsEquivalentTo(["package-lock.json"]);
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
        await Assert.That(result[0].Files).IsEquivalentTo(["a/package-lock.json", "b/package-lock.json"], CollectionOrdering.Matching);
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

    [Test]
    public async Task Of_ASecondDeclaredVersionWithNoLockFile_NamesTheManifestsThatDeclareIt()
    {
        var result = Of(
            [Integration("nuget", "Newtonsoft.Json", "13.0.3")],
            [],
            Decl("Newtonsoft.Json", "13.0.3", "a/a.csproj"),
            Decl("newtonsoft.json", "13.0.1", "c/c.csproj"),
            Decl("Newtonsoft.Json", "13.0.1", "b/b.csproj"),
            Decl("Newtonsoft.Json", null, "d/d.csproj"));

        await Assert.That(result.Select(p => p.Version)).IsEquivalentTo(["13.0.1"]);
        await Assert.That(result[0].Files).IsEquivalentTo(["b/b.csproj", "c/c.csproj"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("b/b.csproj", "b/packages.lock.json", false)]
    [Arguments("Directory.Packages.props", "b/packages.lock.json", false)]
    [Arguments(@"src\b\b.csproj", @"src\b\packages.lock.json", false)]
    [Arguments(@"src\b\b.csproj", @"src\a\packages.lock.json", true)]
    [Arguments("b/b.csproj", "a/packages.lock.json", true)]
    [Arguments("b/b.csproj", "bc/packages.lock.json", true)]
    [Arguments("b/b.csproj", "packages.lock.json", true)]
    [Arguments("App.csproj", "tests/packages.lock.json", true)]
    public async Task Of_ADeclaredMinimumVersion_IsCheckedUnlessALockFileThatCoversItResolvesThePackage(
        string manifest, string lockFile, bool isChecked)
    {
        var result = Of(
            [Integration("nuget", "Newtonsoft.Json", "13.0.3")],
            [Snap("newtonsoft.json", "nuget", "13.0.3", lockFile)],
            Decl("Newtonsoft.Json", "13.0.1", manifest));

        await Assert.That(result.Any(p => p.Version == "13.0.1")).IsEqualTo(isChecked)
            .Because("a lock file says which version really runs, but only for the project in its folder");
    }

    [Test]
    [Arguments("a/packages.lock.json", true)]
    [Arguments("b/packages.lock.json", false)]
    public async Task Of_ACentralMinimumVersion_IsCheckedWhileAProjectUsingItHasNoLockFile(string secondLock, bool isChecked)
    {
        var result = Of(
            [Integration("nuget", "Newtonsoft.Json", "13.0.3")],
            [
                Snap("Newtonsoft.Json", "nuget", "13.0.3", "a/packages.lock.json"),
                Snap("Newtonsoft.Json", "nuget", "13.0.3", secondLock),
            ],
            Decl("Newtonsoft.Json", "13.0.1", "Directory.Packages.props"),
            Decl("Newtonsoft.Json", null, "a/a.csproj"),
            Decl("Newtonsoft.Json", null, "b/b.csproj"));

        await Assert.That(result.Any(p => p.Version == "13.0.1")).IsEqualTo(isChecked)
            .Because("a project without a lock file restores the central version");
    }

    [Test]
    public async Task Of_ACentralMinimumVersion_IgnoresAProjectWithItsOwnVersion()
    {
        var result = Of(
            [Integration("nuget", "Newtonsoft.Json", "13.0.3")],
            [Snap("Newtonsoft.Json", "nuget", "13.0.3", "a/packages.lock.json")],
            Decl("Newtonsoft.Json", "13.0.1", "Directory.Packages.props"),
            Decl("Newtonsoft.Json", null, "a/a.csproj"),
            Decl("Newtonsoft.Json", "12.0.1", "b/b.csproj"));

        await Assert.That(result.Select(p => p.Version)).IsEquivalentTo(["12.0.1"]);
    }

    [Test]
    public async Task Of_AVersionBothLockedAndDeclared_NamesBothFiles()
    {
        var result = Of(
            [Integration("nuget", "Newtonsoft.Json", "13.0.3")],
            [Snap("Newtonsoft.Json", "nuget", "13.0.1", "a/packages.lock.json")],
            Decl("Newtonsoft.Json", "13.0.1", "b/b.csproj"));

        await Assert.That(result.Single().Files).IsEquivalentTo(["a/packages.lock.json", "b/b.csproj"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("b/b.csproj", "b/b.csproj", true)]
    [Arguments("b/b.csproj", "a/a.csproj", false)]
    [Arguments("src/b/b.csproj", "src/Directory.Build.props", true)]
    [Arguments("src/b/b.csproj", "tests/Directory.Build.props", false)]
    [Arguments("b/packages.lock.json", "Directory.Build.props", false)]
    public async Task MayStillBeDeclared_IsTrueForAnUnreadFileThatCanHoldTheVersion(string file, string unread, bool expected)
    {
        await Assert.That(TransitivePackages.MayStillBeDeclared([file], [unread])).IsEqualTo(expected);
    }

    [Test]
    public async Task Of_AnExactPin_IsCheckedWhateverTheLockFileResolves()
    {
        var result = Of(
            [Integration("nuget", "Newtonsoft.Json", "13.0.3")],
            [Snap("Newtonsoft.Json", "nuget", "13.0.3", "packages.lock.json")],
            Decl("Newtonsoft.Json", "13.0.1", "b.csproj", pinned: true));

        await Assert.That(result.Select(p => p.Version)).IsEquivalentTo(["13.0.1"]);
    }
}
