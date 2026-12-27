using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownReportFormatterAdvisoryScoreTests
{
    [Test]
    public async Task ToMarkdown_AdvisoryWorseThanTheReportsOwnGrade_StatesTheAdvisorysSeverity()
    {
        var markdown = Row(
            "nuget", "Polly", "8.4.1", "8.5.0",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("Summary.", Severity.Low, new ChangeReportMetadata([], [], [], [])),
                [],
                [],
                [new SecurityAdvisory("GHSA-1", "CRITICAL", null, "", "", "")])).ToMarkdown();

        await Assert.That(markdown).Contains("**Severity:** Critical");
    }

    [Test]
    public async Task ToMarkdown_AdvisoryWithCvssScore_ShowsItBesideTheBand()
    {
        var markdown = Row(
            "npm", "left-pad", "1.0.0", "1.0.1",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: Critical", Severity.Critical),
                [],
                [],
                [
                    new SecurityAdvisory(
                        Id: "GHSA-scored",
                        Severity: "Critical",
                        CvssScore: 9.8,
                        Summary: "remote code execution",
                        FixedVersion: "1.0.2",
                        Url: "https://osv.dev/GHSA-scored"),
                ])).ToMarkdown();

        await Assert.That(markdown).Contains("**GHSA-scored** (Critical, CVSS 9.8)")
            .Because("a bare \"(Critical, 9.8)\" invites \"9.8 what?\", and the score is culture-invariant, never 9,8");
    }

    [Test]
    public async Task ToMarkdown_ScoreOnTheRangeCeiling_KeepsTheDecimal()
    {
        var markdown = Row(
            "npm", "left-pad", "1.0.0", "1.0.1",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: Critical", Severity.Critical),
                [],
                [],
                [
                    new SecurityAdvisory(
                        Id: "GHSA-ten",
                        Severity: "Critical",
                        CvssScore: 10.0,
                        Summary: "maximum score",
                        FixedVersion: "1.0.2",
                        Url: "https://osv.dev/GHSA-ten"),
                ])).ToMarkdown();

        await Assert.That(markdown).Contains("**GHSA-ten** (Critical, CVSS 10.0)")
            .Because("default formatting prints \"CVSS 10\", but CVSS is quoted to one decimal, so the ceiling is too");
    }

    [Test]
    public async Task ToMarkdown_AdvisoryWithNoCvssScore_ShowsTheBandAlone()
    {
        var markdown = Row(
            "npm", "left-pad", "1.0.0", "1.0.1",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: Critical", Severity.Critical),
                [],
                [],
                [
                    new SecurityAdvisory(
                        Id: "GHSA-band",
                        Severity: "Medium",
                        CvssScore: null,
                        Summary: "band only",
                        FixedVersion: "1.0.2",
                        Url: "https://osv.dev/GHSA-band"),
                ])).ToMarkdown();

        await Assert.That(markdown).Contains("**GHSA-band** (Medium)")
            .Because("many sources state no score, and that common case gets no empty parenthetical");
        await Assert.That(markdown).DoesNotContain("CVSS");
    }
}
