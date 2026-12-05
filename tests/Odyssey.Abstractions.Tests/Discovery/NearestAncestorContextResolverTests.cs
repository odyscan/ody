
namespace Odyssey.Abstractions.Discovery.Tests;

public sealed class NearestAncestorContextResolverTests
{
    [Test]
    public async Task Resolve_NearerDirectoryHasValue_PrefersItOverRoot()
    {
        var byDirectory = new Dictionary<string, string>
        {
            [""] = "18",
            ["packages/web"] = "20",
        };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "packages/web/package.json");

        await Assert.That(resolved).IsEqualTo("20");
    }

    [Test]
    public async Task Resolve_NoNearerValue_FallsBackToRoot()
    {
        var byDirectory = new Dictionary<string, string> { [""] = "18" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "packages/web/package.json");

        await Assert.That(resolved).IsEqualTo("18");
    }

    [Test]
    public async Task Resolve_NoAncestorHasValue_ReturnsNull()
    {
        var byDirectory = new Dictionary<string, string> { ["packages/api"] = "20" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "packages/web/package.json");

        await Assert.That(resolved).IsNull()
            .Because("a sibling has a value but no ancestor does, so the walk reaches the root empty-handed");
    }

    [Test]
    public async Task Resolve_ManifestOwnDirectoryHasValue_ReturnsIt()
    {
        var byDirectory = new Dictionary<string, string> { ["packages/web"] = "20" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "packages/web/package.json");

        await Assert.That(resolved).IsEqualTo("20");
    }

    [Test]
    public async Task Resolve_ValueOnAnAncestorBetweenTheManifestAndTheRoot_ReturnsIt()
    {
        var byDirectory = new Dictionary<string, string> { ["packages"] = "20" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "packages/web/package.json");

        await Assert.That(resolved).IsEqualTo("20");
    }

    [Test]
    public async Task Resolve_IntermediateDirectoryWithoutValue_KeepsWalkingUp()
    {
        var byDirectory = new Dictionary<string, string> { [""] = "18" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "packages/web/app/package.json");

        await Assert.That(resolved).IsEqualTo("18");
    }

    [Test]
    public async Task Resolve_BackslashSeparators_AreNormalized()
    {
        var byDirectory = new Dictionary<string, string> { ["packages/web"] = "20" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, @"packages\web\package.json");

        await Assert.That(resolved).IsEqualTo("20");
    }

    [Test]
    public async Task Resolve_RootManifestWithRootValue_ReturnsRootValue()
    {
        var byDirectory = new Dictionary<string, string> { [""] = "18" };

        var resolved = NearestAncestorContextResolver.Resolve(byDirectory, "package.json");

        await Assert.That(resolved).IsEqualTo("18");
    }

    [Test]
    public async Task BuildDirectoryMap_KeysEachFileByItsDirectory()
    {
        EnvironmentContextFile[] contexts =
        [
            new("Directory.Build.props", "net8.0"),
            new("packages/web/Directory.Build.props", "net9.0"),
        ];

        var map = NearestAncestorContextResolver.BuildDirectoryMap(contexts);

        await Assert.That(map[""]).IsEqualTo("net8.0");
        await Assert.That(map["packages/web"]).IsEqualTo("net9.0");
    }

    [Test]
    public async Task BuildDirectoryMap_SameDirectoryFiles_FirstWins()
    {
        EnvironmentContextFile[] contexts =
        [
            new(".nvmrc", "20"),
            new(".node-version", "18"),
        ];

        var map = NearestAncestorContextResolver.BuildDirectoryMap(contexts);

        await Assert.That(map[""]).IsEqualTo("20").Because("npm puts .nvmrc first to prefer it over .node-version");
    }
}
