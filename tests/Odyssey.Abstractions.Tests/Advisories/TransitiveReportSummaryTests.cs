using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class TransitiveReportSummaryTests
{
    [Test]
    [Arguments(1, "1 security advisory affects it.")]
    [Arguments(2, "2 security advisories affect it.")]
    public async Task Build_MatchesTheNounToTheAdvisoryCount(int advisoryCount, string expectedEnding)
    {
        await Assert.That(TransitiveReportSummary.Build("debug", "4.3.4", advisoryCount)).EndsWith(expectedEnding);
    }
}
