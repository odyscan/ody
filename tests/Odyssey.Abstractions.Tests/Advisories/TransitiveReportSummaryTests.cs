using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class TransitiveReportSummaryTests
{
    [Test]
    [Arguments(1, "1 security advisory affects it.")]
    [Arguments(2, "2 security advisories affect it.")]
    public async Task Build_MatchesTheNounToTheAdvisoryCount(int advisoryCount, string expectedEnding)
    {
        await Assert.That(TransitiveReportSummary.Build("debug", "4.3.4", ["yarn.lock"], advisoryCount)).EndsWith(expectedEnding);
    }

    [Test]
    [Arguments("web/yarn.lock", "The lock files resolve debug 4.3.4 through another dependency, and 1 ")]
    [Arguments("web/package.json", "The repository also declares debug 4.3.4, and 1 ")]
    public async Task Build_SaysWhereTheVersionComesFrom(string file, string expectedStart)
    {
        await Assert.That(TransitiveReportSummary.Build("debug", "4.3.4", ["yarn.lock", file], 1)).StartsWith(expectedStart);
    }
}
