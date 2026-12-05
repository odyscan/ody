using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Reporting;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class ReportGradeExtensionsTests
{
    private static SecurityAdvisory Advisory(string severity) =>
        new("GHSA-0000", severity, CvssScore: null, "summary", "2.0.0", "https://osv.dev");

    [Test]
    [Arguments("CRITICAL", Severity.Critical)]
    [Arguments("HIGH", Severity.High)]
    [Arguments("MODERATE", Severity.Medium)]
    [Arguments("LOW", Severity.Low)]
    public async Task GradedBy_LowOwnGrade_IsTheAdvisorysBand(string severity, Severity expected)
    {
        await Assert.That(Severity.Low.GradedBy([Advisory(severity)])).IsEqualTo(expected);
    }

    [Test]
    [Arguments(Severity.Low)]
    [Arguments(Severity.Medium)]
    [Arguments(Severity.High)]
    [Arguments(Severity.Critical)]
    public async Task GradedBy_NoAdvisories_KeepsItsOwnGrade(Severity ownGrade)
    {
        await Assert.That(ownGrade.GradedBy([])).IsEqualTo(ownGrade);
    }

    [Test]
    public async Task GradedBy_CurrentVersionVerdict_IsTheWorseOfItsStandingAndItsAdvisories()
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = FrozenState.None,
            HasAdvisory = true,
            AdvisoryUnavailable = false,
            ConcludedStanding = RegistryStanding.Delisted,
        });

        await Assert.That(verdict.GradedBy([Advisory("LOW")])).IsEqualTo(Severity.Medium);
        await Assert.That(verdict.GradedBy([Advisory("HIGH")])).IsEqualTo(Severity.High);
    }

    [Test]
    public async Task GradedBy_EverySeverityWithNoAdvisories_KeepsItself()
    {
        foreach (var severity in Enum.GetValues<Severity>())
            await Assert.That(severity.GradedBy([])).IsEqualTo(severity);
    }

    [Test]
    public async Task GradedBy_ASeverityOutsideTheEnum_GradesLow()
    {
        await Assert.That(((Severity)7).GradedBy([])).IsEqualTo(Severity.Low)
            .Because("a value outside the enum only comes from corrupt data, and it grades Low as it always has");
    }
}
