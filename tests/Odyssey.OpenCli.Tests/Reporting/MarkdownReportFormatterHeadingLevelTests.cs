using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownReportFormatterHeadingLevelTests
{
    [Test]
    public async Task ToMarkdown_HeadingLevel_DemotesEveryHeadingAndLeavesFencedTextAlone()
    {
        var markdown = Row(
            "nuget", "Polly", "8.4.0", "8.6.0",
            new ChangeReportContent(
                DateTime.MinValue,
                new ChangeReportResult("s", Severity.High, new ChangeReportMetadata(["gone"], [], [], [])),
                [
                    new ChangeReportContent.IntermediateVersion("8.5.0", DateTime.MinValue, ["# not a heading"]),
                    new ChangeReportContent.IntermediateVersion("8.6.0", DateTime.MinValue, []),
                ],
                [],
                [new SecurityAdvisory("GHSA-x", "High", null, "", "", "")])).ToMarkdown(headingLevel: 2).ReplaceLineEndings("\n");

        await Assert.That(markdown).StartsWith("## nuget · Polly 8.4.0 → 8.6.0\n");
        await Assert.That(markdown).Contains("\n### ⚠ Security advisory");
        await Assert.That(markdown).Contains("\n### Versions in this upgrade\n");
        await Assert.That(markdown).Contains("\n#### 8.5.0\n");
        await Assert.That(markdown).Contains("\n### Breaking changes\n");
        await Assert.That(markdown).Contains("\n# not a heading\n");
    }

    [Test]
    [Arguments(0)]
    [Arguments(5)]
    public async Task ToMarkdown_HeadingLevelOutsideOneToFour_Throws(int headingLevel)
    {
        await Assert.That(() => Row(
            "nuget", "Polly", "8.4.0", "8.5.0",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("s", Severity.Low),
                [],
                [],
                [])).ToMarkdown(headingLevel: headingLevel)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ToMarkdown_DeepestHeadingLevel_NestsSectionsWithinMarkdownsSixLevels()
    {
        var markdown = Row(
            "nuget", "Polly", "8.4.0", "8.6.0",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("s", Severity.Low),
                [
                    new ChangeReportContent.IntermediateVersion("8.5.0", DateTime.MinValue, []),
                    new ChangeReportContent.IntermediateVersion("8.6.0", DateTime.MinValue, []),
                ],
                [],
                [])).ToMarkdown(headingLevel: 4).ReplaceLineEndings("\n");

        await Assert.That(markdown).StartsWith("#### nuget · Polly 8.4.0 → 8.6.0\n");
        await Assert.That(markdown).Contains("\n##### Versions in this upgrade\n");
        await Assert.That(markdown).Contains("\n###### 8.5.0\n");
    }
}
