using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class AdvisoryBoundsTests
{
    [Test]
    public async Task MaxSeverity_AdmitsTheLongestCvssVector()
    {
        const string LongestRealisticV4Vector =
            "CVSS:4.0/AV:N/AC:L/AT:N/PR:N/UI:N/VC:H/VI:H/VA:H/SC:H/SI:H/SA:H"
            + "/E:A/CR:H/IR:H/AR:H/MAV:N/MAC:L/MAT:N/MPR:N/MUI:N/MVC:H/MVI:H/MVA:H/MSC:H/MSI:S/MSA:S"
            + "/S:P/AU:Y/R:I/V:C/RE:H/U:Red";

        await Assert.That(LongestRealisticV4Vector.Length).IsLessThan(AdvisoryBounds.MaxSeverityLength)
            .Because("a source with no band stores the whole vector, so a lower cap would blank its only severity");
    }
}
