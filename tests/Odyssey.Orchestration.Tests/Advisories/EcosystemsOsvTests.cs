using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Advisories.Tests;

public sealed class EcosystemsOsvTests
{
    /// <summary>
    /// Whether OSV indexes an ecosystem and whether its feed is public must agree. A public registry without an
    /// OSV name risks a false "checked and clean"; an OSV name without a public registry is never queried.
    /// </summary>
    [Test]
    [Arguments("nuget", "https://api.nuget.org/v3/index.json")]
    [Arguments("npm", "https://registry.npmjs.org")]
    [Arguments("rest-api", "https://api.example.com")]
    public async Task IsOsvIndexed_CoversTheSameEcosystemsAsThePublicRegistries(string ecosystem, string feedUrl)
    {
        var osvIndexed = BuiltInEcosystems.Facts.IsOsvIndexed(ecosystem);
        var hasPublicRegistry = BuiltInEcosystems.Facts.IsPublicFeed(ecosystem, feedUrl);

        await Assert.That(osvIndexed).IsEqualTo(hasPublicRegistry);
    }

    [Test]
    [Arguments("npm", "https://registry.npmjs.org", true)]
    [Arguments("npm", "https://npm.example.corp", false)]
    [Arguments("rest-api", "https://api.example.com", false)]
    public async Task IsOsvEligible_AsksBothAllowlists(string ecosystem, string feedUrl, bool expected)
    {
        await Assert.That(BuiltInEcosystems.Facts.IsOsvEligible(ecosystem, feedUrl)).IsEqualTo(expected);
    }
}
