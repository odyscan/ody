using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownDigestFormatterTests
{
    private const int MaxLines = 60;

    private const int MaxChars = 2000 * 4;

    private static readonly DateTime Released = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    private static ChangeReportContent.IntermediateVersion Version(int minor, params string[] notes) =>
        new($"1.{minor}.0", Released, notes) { NoNotesReason = notes.Length == 0 ? "no source configured" : string.Empty };

    private static SecurityAdvisory Advisory(int n) =>
        new($"GHSA-000{n}", "high", 7.5, "A flaw", "1.5.0", "https://example.test/advisory");

    /// <summary>200 versions, 2 with notes, 3 advisories and 100 long breaking changes.</summary>
    private static ChangeReportRecord Large()
    {
        var filler = Enumerable.Range(0, 98).Select(n => $"Breaking {n} " + new string('x', 180)).ToArray();
        var versions = Enumerable.Range(0, 200).Select(minor => Version(minor)).ToArray();
        versions[5] = Version(5, "### Breaking Changes\n" + string.Join('\n', filler.Select(f => "- " + f)));
        versions[10] = Version(10, "### Breaking Changes\n- Drop the old API");
        versions[150] = Version(150, "### Breaking Changes\n- Rename the client");
        string[] breaking = ["Drop the old API", "Rename the client", .. filler];
        var metadata = new ChangeReportMetadata(breaking, ["The sync methods"], ["A feature"], ["A step"]);

        return Row(
            "npm", "big", "1.0.0", "1.199.0",
            new ChangeReportContent(
                Released,
                new ChangeReportResult("Severity: Critical", Severity.Critical, metadata),
                versions,
                ["package.json"],
                [Advisory(1), Advisory(2), Advisory(3)]));
    }

    [Test]
    public async Task ToDigestMarkdown_LargeReport_StaysInsideTheLimits()
    {
        var markdown = Large().ToDigestMarkdown("ody report show --full");

        await Assert.That(markdown.Split('\n').Length).IsLessThanOrEqualTo(MaxLines);
        await Assert.That(markdown.Length).IsLessThanOrEqualTo(MaxChars).Because("a digest is about 2k tokens");
    }

    [Test]
    public async Task ToDigestMarkdown_LargeReport_ShowsEveryAdvisoryAndChangesWithTheirVersions()
    {
        var markdown = Large().ToDigestMarkdown("ody report show --full");

        foreach (var id in new[] { "GHSA-0001", "GHSA-0002", "GHSA-0003" })
        {
            await Assert.That(markdown).Contains(id);
        }
        await Assert.That(markdown).Contains("- 1.150.0: Rename the client");
        await Assert.That(markdown).Contains("- 1.10.0: Drop the old API");
    }

    [Test]
    public async Task ToDigestMarkdown_LargeReport_CountsWhatItLeavesOutWithTheCommand()
    {
        var markdown = Large().ToDigestMarkdown("ody report show --full");

        await Assert.That(markdown).Contains("200 versions, 3 with notes. Without notes: 197 no source configured.");
        await Assert.That(markdown).Contains("Left out: 73 breaking changes, 1 other change, 1 new feature, 1 migration step.");
        await Assert.That(markdown).Contains("`ody report show --full npm:big`");
    }

    [Test]
    public async Task ToDigestMarkdown_ForTheShell_NamesTheFullReportAsTypedThere()
    {
        var markdown = Large().ToDigestMarkdown("report show --full");

        await Assert.That(markdown).Contains("Full report: `report show --full npm:big`");
    }

    [Test]
    public async Task ToDigestMarkdown_APackageNameAShellWouldRun_CountsWhatItLeavesOutWithoutACommand()
    {
        var markdown = (Large() with { Identifier = "x; echo hi" }).ToDigestMarkdown("ody report show --full");

        await Assert.That(markdown).Contains(
            "1 migration step. No command for the full report: the package name is not safe to paste into a shell.");
        await Assert.That(markdown).DoesNotContain("ody report show");
    }

    [Test]
    public async Task ToDigestMarkdown_NeverWritesALinePerVersion()
    {
        var markdown = Large().ToDigestMarkdown("ody report show --full");

        await Assert.That(markdown).DoesNotContain("No release notes");
        await Assert.That(markdown).DoesNotContain("### 1.3.0");
    }

    [Test]
    public async Task ToDigestMarkdown_SmallReport_LeavesNothingOut()
    {
        var metadata = new ChangeReportMetadata(["Drop the old API"], [], [], []);
        var markdown = Row(
            "npm", "small", "1.0.0", "1.1.0",
            new ChangeReportContent(
                Released,
                new ChangeReportResult("Severity: Critical", Severity.Critical, metadata),
                [Version(1, "### Breaking Changes\n- Drop the old API")],
                [],
                [])).ToDigestMarkdown("ody report show --full");

        await Assert.That(markdown).Contains("- 1.1.0: Drop the old API");
        await Assert.That(markdown).DoesNotContain("Left out");
        await Assert.That(markdown).DoesNotContain("--full").Because("nothing is left out, so the full report adds nothing");
        await Assert.That(markdown).DoesNotContain("Migration guides").Because("a report with no guide shows no empty heading");
    }
}
