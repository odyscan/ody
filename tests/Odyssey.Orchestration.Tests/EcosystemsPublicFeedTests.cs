using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests;

/// <summary>
/// Saying "public" too readily is dangerous, for example letting a private package name reach the public
/// OSV API, so the edge cases are tested directly.
/// </summary>
public sealed class EcosystemsPublicFeedTests
{
    [Test]
    [Arguments("nuget", "https://api.nuget.org/v3/index.json")]
    [Arguments("nuget", "https://www.nuget.org/api/v2")]
    [Arguments("NuGet", "https://API.NuGet.org/v3/index.json")]
    [Arguments("npm", "https://registry.npmjs.org")]
    [Arguments("npm", "https://registry.npmjs.org/")]
    [Arguments("npm", "https://registry.npmjs.org/lodash")]
    public async Task IsPublicFeed_ForKnownPublicFeed_IsTrue(string ecosystem, string sourceUrl)
    {
        await Assert.That(BuiltInEcosystems.Facts.IsPublicFeed(ecosystem, sourceUrl)).IsTrue();
    }

    [Test]
    public async Task IsPublicFeed_ForYarnsRegistryHost_IsTrue()
    {
        await Assert.That(BuiltInEcosystems.Facts.IsPublicFeed("npm", "https://registry.yarnpkg.com/")).IsTrue()
            .Because("it is a second hostname for npm's own registry, which yarn.lock files name");
    }

    [Test]
    [Arguments("nuget", "https://nuget.org/v3/index.json")]
    [Arguments("npm", "https://npmjs.org")]
    [Arguments("npm", "https://yarnpkg.com")]
    public async Task IsPublicFeed_ForTheBareDomain_IsFalse(string ecosystem, string sourceUrl)
    {
        await Assert.That(BuiltInEcosystems.Facts.IsPublicFeed(ecosystem, sourceUrl)).IsFalse()
            .Because("the bare domain is no feed host; only its subdomains are");
    }

    [Test]
    [Arguments("nuget", "https://acme.jfrog.io/artifactory/api/nuget/v3/index.json")]
    [Arguments("nuget", "https://pkgs.dev.azure.com/acme/_packaging/feed/nuget/v3/index.json")]
    [Arguments("npm", "https://npm.pkg.github.com")]
    [Arguments("npm", "https://acme.jfrog.io/artifactory/api/npm/npm")]
    [Arguments("nuget", "https://nuget.org.evil.com/v3/index.json")]
    [Arguments("nuget", "https://evil-nuget.org/v3/index.json")]
    [Arguments("npm", "https://evil-npmjs.org/")]
    [Arguments("npm", "https://registry.npmjs.org.evil.com")]
    [Arguments("nuget", "https://registry.npmjs.org")]
    [Arguments("npm", "https://api.nuget.org/v3/index.json")]
    [Arguments("nuget", "http://api.nuget.org/v3/index.json")]
    [Arguments("rest-api", "https://api.nuget.org/v3/index.json")]
    [Arguments("rest-api", "https://api.stripe.com/")]
    [Arguments("maven", "https://repo.maven.apache.org/maven2")]
    [Arguments("unknown", "https://api.nuget.org/v3/index.json")]
    [Arguments("nuget", "not-a-url")]
    [Arguments("nuget", "/v3/index.json")]
    [Arguments("nuget", "")]
    public async Task IsPublicFeed_ForPrivateOrUntrustedFeed_IsFalse(string ecosystem, string sourceUrl)
    {
        await Assert.That(BuiltInEcosystems.Facts.IsPublicFeed(ecosystem, sourceUrl)).IsFalse();
    }
}
