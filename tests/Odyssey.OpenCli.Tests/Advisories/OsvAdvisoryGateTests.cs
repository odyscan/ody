using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Tests.Reporting;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Advisories;

public sealed class OsvAdvisoryGateTests
{
    private static readonly OsvAdvisoryGate Gate = new(FakeSecurityAdvisoryProvider.Clean, BuiltInEcosystems.Facts);

    [Test]
    [Arguments("npm", "4.17.20", "https://registry.npmjs.org", true, "")]
    [Arguments("nuget", "13.0.3", "https://api.nuget.org/v3/index.json", true, "")]
    [Arguments("npm", "4.17.20", "https://npm.example.corp", false, "a private feed's package name must never reach OSV")]
    [Arguments("nuget", "13.0.3", "https://pkgs.dev.azure.com/acme/_packaging/feed/nuget/v3/index.json", false,
        "a private feed's package name must never reach OSV")]
    [Arguments("npm", "", "https://registry.npmjs.org", false, "with no version there is nothing to ask about")]
    [Arguments("npm", null, "https://registry.npmjs.org", false, "with no version there is nothing to ask about")]
    [Arguments("rest-api", "1.0.0", "https://api.example.com", false, "OSV does not index the ecosystem")]
    public async Task IsEligible_OnlyAVersionFromAPublicFeedOsvIndexes(
        string ecosystem, string? version, string feedUrl, bool expected, string because)
    {
        await Assert.That(Gate.IsEligible(ecosystem, version, feedUrl)).IsEqualTo(expected).Because(because);
    }
}
