namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmSourceMapTests
{
    [Test]
    public async Task ResolveUrl_UnscopedPackage_ReturnsDefaultRegistry()
    {
        var map = new NpmSourceMap { DefaultRegistry = "https://registry.company.com" };

        var result = map.ResolveUrl("lodash");

        await Assert.That(result).IsEqualTo("https://registry.company.com");
    }

    [Test]
    public async Task ResolveUrl_EmptyPackageId_ReturnsDefaultRegistry()
    {
        var map = new NpmSourceMap { DefaultRegistry = "https://registry.company.com" };

        var result = map.ResolveUrl("");

        await Assert.That(result).IsEqualTo("https://registry.company.com");
    }

    [Test]
    public async Task ResolveUrl_ScopedPackageWithMatchingScope_ReturnsScopedRegistry()
    {
        var map = new NpmSourceMap
        {
            ScopedRegistries = new Dictionary<string, string>
            {
                ["@acme"] = "https://npm.acme.com"
            }
        };

        var result = map.ResolveUrl("@acme/widgets");

        await Assert.That(result).IsEqualTo("https://npm.acme.com");
    }

    [Test]
    public async Task ResolveUrl_ScopedPackageWithoutMatchingScope_ReturnsDefaultRegistry()
    {
        var map = new NpmSourceMap
        {
            DefaultRegistry = "https://registry.company.com",
            ScopedRegistries = new Dictionary<string, string>
            {
                ["@acme"] = "https://npm.acme.com"
            }
        };

        var result = map.ResolveUrl("@other/widgets");

        await Assert.That(result).IsEqualTo("https://registry.company.com");
    }

    [Test]
    public async Task ResolveUrl_ScopedPackageDifferentCasing_MatchesScope()
    {
        var map = new NpmSourceMap
        {
            ScopedRegistries = new Dictionary<string, string>
            {
                ["@acme"] = "https://npm.acme.com"
            }
        };

        var result = map.ResolveUrl("@ACME/widgets");

        await Assert.That(result).IsEqualTo("https://npm.acme.com");
    }

    [Test]
    public async Task ResolveUrl_EmptyMap_ReturnsNpmjsDefault()
    {
        var map = new NpmSourceMap();

        var result = map.ResolveUrl("lodash");

        await Assert.That(result).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
    }

    [Test]
    public async Task ResolveUrl_ScopedPackageWithEmptyMap_ReturnsNpmjsDefault()
    {
        var map = new NpmSourceMap();

        var result = map.ResolveUrl("@acme/widgets");

        await Assert.That(result).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
    }
}
