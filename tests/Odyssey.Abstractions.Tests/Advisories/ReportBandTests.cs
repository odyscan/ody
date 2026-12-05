using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class ReportBandTests
{
    [Test]
    [Arguments(ReportBand.Low, new string[0], ReportBand.Low)]
    [Arguments(ReportBand.High, new string[0], ReportBand.High)]
    [Arguments(ReportBand.Low, new[] { "Medium" }, ReportBand.Medium)]
    [Arguments(ReportBand.Critical, new[] { "Low" }, ReportBand.Critical)]
    [Arguments(ReportBand.Medium, new[] { "Low", "High" }, ReportBand.High)]
    [Arguments(ReportBand.Low, new[] { "None" }, ReportBand.Low)]
    public async Task Graded_IsTheWorseOfItsOwnGradeAndItsAdvisories(ReportBand ownBand, string[] severities, ReportBand expected)
    {
        await Assert.That(ReportBand.Graded(ownBand, severities)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null, false, false, ReportBand.Low)]
    [Arguments(RegistryStanding.Delisted, false, false, ReportBand.Medium)]
    [Arguments(RegistryStanding.Removed, false, false, ReportBand.Critical)]
    [Arguments(null, true, false, ReportBand.Medium)]
    [Arguments(RegistryStanding.Removed, true, false, ReportBand.Critical)]
    [Arguments(null, false, true, ReportBand.Medium)]
    [Arguments(RegistryStanding.Removed, false, true, ReportBand.Critical)]
    public async Task CurrentVersionOwn_IsTheWorstOfItsStandingASunsetAndADeprecation(
        RegistryStanding? standing, bool hasSunset, bool deprecated, ReportBand expected)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = FrozenState.None,
            HasAdvisory = false,
            AdvisoryUnavailable = false,
            ConcludedStanding = standing,
            HasSunset = hasSunset,
            Deprecation = deprecated ? "1.0.0 is deprecated by its registry." : "",
        });

        await Assert.That(ReportBand.CurrentVersionOwn(verdict)).IsEqualTo(expected);
    }
}
