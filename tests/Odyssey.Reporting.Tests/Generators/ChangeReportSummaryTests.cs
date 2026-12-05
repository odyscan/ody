using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Tests.Generators;

public sealed class ChangeReportSummaryTests
{
    private static readonly ReportRequest Request = new("Test", "npm", "1.0.0", "2.0.0", []);

    [Test]
    public async Task Format_WithTrailingParts_AppendsThemInOrder()
    {
        var summary = ChangeReportSummary.Format(Request, Severity.Critical, 2, 1, "12 new endpoint(s)", "3 new schema(s)");

        await Assert.That(summary).IsEqualTo(
            "Severity: Critical, upgrade 1.0.0 → 2.0.0, 2 breaking change(s), 1 new feature(s), 12 new endpoint(s), 3 new schema(s)");
    }

    [Test]
    public async Task Format_WithoutTrailingParts_EndsAtTheCounts()
    {
        var summary = ChangeReportSummary.Format(Request, Severity.Low, 0, 0);

        await Assert.That(summary).IsEqualTo("Severity: Low, upgrade 1.0.0 → 2.0.0");
    }
}
