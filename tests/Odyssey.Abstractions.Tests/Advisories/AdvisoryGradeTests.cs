using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class AdvisoryGradeTests
{
    [Test]
    [Arguments("Critical", ReportBand.Critical)]
    [Arguments("High", ReportBand.High)]
    [Arguments("Medium", ReportBand.Medium)]
    [Arguments("Low", ReportBand.Low)]
    [Arguments("None", ReportBand.Low)]
    [Arguments("CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H", ReportBand.High)]
    [Arguments("", ReportBand.High)]
    public async Task Band_OneAdvisory_GradesByWhatItStated(string severity, ReportBand expected)
    {
        await Assert.That(AdvisoryGrade.Band([severity])).IsEqualTo(expected);
    }

    [Test]
    public async Task Band_SeveralAdvisories_IsTheWorst()
    {
        await Assert.That(AdvisoryGrade.Band(["Low", "Critical", "Medium"])).IsEqualTo(ReportBand.Critical);
    }

    [Test]
    public async Task Band_UnknownBesideCritical_IsCritical()
    {
        await Assert.That(AdvisoryGrade.Band(["", "Critical"])).IsEqualTo(ReportBand.Critical);
    }

    [Test]
    public async Task Band_NoAdvisories_IsNone()
    {
        await Assert.That(AdvisoryGrade.Band([])).IsNull();
    }
}
