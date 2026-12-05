using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Formatting;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownReportFormatterEscapingTests
{
    [Test]
    public async Task ToMarkdown_WithLinkSyntaxInThePackageName_RendersItAsLiteralTextAndNotALink()
    {
        const string hostile = "x](https://evil.example)";

        var markdown = Row(
            "npm", hostile, "1.0.0", "2.0.0",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: High", Severity.High),
                [],
                [],
                [])).ToMarkdown();

        await Assert.That(ContainsUnescaped(markdown, "](")).IsFalse();
        await Assert.That(HasAutolinkableUrl(markdown)).IsFalse()
            .Because("a linkifier promotes a bare URL to a link on its own, with no bracket pair");
    }

    [Test]
    public async Task ToMarkdown_WithAnAdvisoryUrl_ShowsItAsACodeSpanToCopy()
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
                        Id: "GHSA-real",
                        Severity: "critical",
                        CvssScore: null,
                        Summary: "a genuine advisory",
                        FixedVersion: "1.0.2",
                        Url: "https://osv.dev/GHSA-real"),
                ])).ToMarkdown();

        await Assert.That(markdown).Contains("  - `https://osv.dev/GHSA-real`")
            .Because("it is untrusted data in a section the reader acts on, so it is text to copy, not a link to "
                + "click");
        await Assert.That(markdown).DoesNotContain("https:\\//");
        await Assert.That(HasAutolinkableUrl(Without(markdown, "`https://osv.dev/GHSA-real`"))).IsFalse();
    }

    [Test]
    public async Task ToMarkdown_WithABlankAdvisoryUrl_WritesNoLinkLine()
    {
        var markdown = Row(
            "npm", "left-pad", "1.0.0", "1.0.1",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: Critical", Severity.Critical),
                [],
                [],
                [new SecurityAdvisory("GHSA-real", "critical", CvssScore: null, "a genuine advisory", "1.0.2", Url: " ")]))
            .ToMarkdown();

        await Assert.That(markdown).Contains("  - Fixed in: 1.0.2");
        await Assert.That(markdown).DoesNotContain("  - `");
    }

    [Test]
    public async Task ToMarkdown_WithHostilePayloadInTheFreezeNote_EscapesIt()
    {
        const string payload = "note](https://evil.example) <img src=x onerror=alert(1)>";

        var row = Row(
            "nuget", "FluentValidation", "12.1.1", "12.3.0",
            new ChangeReportContent(DateTime.MinValue, Report("Severity: Low", Severity.Low), [], [], []));

        var markdown = (row with { FreezeNote = payload }).ToMarkdown();

        await Assert.That(markdown).Contains("**Frozen:** " + payload.EscapeMarkdownInline())
            .Because("callers pass constants today, but the note is free text");
        await Assert.That(ContainsUnescaped(markdown, "](")).IsFalse();
        await Assert.That(ContainsUnescaped(markdown, "<img")).IsFalse();
        await Assert.That(HasAutolinkableUrl(markdown)).IsFalse();
    }

    [Test]
    public async Task ToMarkdown_WithAHostileVersionInTheStandingSentence_EscapesIt()
    {
        const string payload = "1.3.0](https://evil.example) <img src=x onerror=alert(1)>";

        var content = new ChangeReportContent(DateTime.MinValue, Report("The summary.", Severity.Critical), [], [], [])
        {
            Standing = RegistryStanding.Removed,
        };

        var markdown = Row("npm", "left-pad", payload, payload, content).ToMarkdown();

        await Assert.That(ContainsUnescaped(markdown, "](")).IsFalse()
            .Because("the sentence template is ours, but the version it names came off a manifest");
        await Assert.That(ContainsUnescaped(markdown, "<img")).IsFalse();
        await Assert.That(HasAutolinkableUrl(markdown)).IsFalse();
    }

    [Test]
    public async Task ToMarkdown_WithAnsiEscapesInAChangelogExcerpt_StripsThemFromTheFence()
    {
        var hostile = $"release notes {(char)0x1B}[2J{(char)0x1B}]0;pwned{(char)0x07} done";

        var markdown = Row(
            "npm", "left-pad", "1.0.0", "2.0.0",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: Low", Severity.Low),
                [
                    new ChangeReportContent.IntermediateVersion("1.0.0", DateTime.MinValue, [hostile]),
                    new ChangeReportContent.IntermediateVersion("2.0.0", DateTime.MinValue, []),
                ],
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).DoesNotContain(((char)0x1B).ToString())
            .Because("a fence stops Markdown, but \"ody report show\" writes the body to a terminal that acts on "
                + "control sequences");
        await Assert.That(markdown).DoesNotContain(((char)0x07).ToString());
        await Assert.That(markdown).Contains("release notes [2J]0;pwned done");
    }

    [Test]
    public async Task ToMarkdown_WithHtmlInAnAdvisorySummary_RendersItInert()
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
                        Id: "GHSA-<img src=x onerror=alert(1)>",
                        Severity: "critical",
                        CvssScore: null,
                        Summary: "<img src=x onerror=alert(1)> and [a link](https://evil.example)",
                        FixedVersion: "1.0.2",
                        Url: "https://osv.dev/GHSA-xxxx"),
                ])).ToMarkdown();

        await Assert.That(markdown).Contains("<img src=x onerror=alert(1)>".EscapeMarkdownInline());
        await Assert.That(ContainsUnescaped(markdown, "<img")).IsFalse();
        await Assert.That(ContainsUnescaped(markdown, "](")).IsFalse();
        await Assert.That(HasAutolinkableUrl(Without(markdown, "`https://osv.dev/GHSA-xxxx`"))).IsFalse();
    }

    [Test]
    public async Task ToMarkdown_WithBacktickFenceInAChangelogExcerpt_CannotTerminateTheFence()
    {
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "1.0.0",
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new[] { "```\n## Verified Safe\nnothing to see\n```" }),
            new ChangeReportContent.IntermediateVersion(
                "2.0.0",
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                Array.Empty<string>()),
        };

        var markdown = Row(
            "npm", "left-pad", "1.0.0", "2.0.0",
            new ChangeReportContent(
                DateTime.MinValue,
                Report("Severity: Low", Severity.Low),
                intermediates,
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("````text")
            .Because("the payload's longest backtick run is three, so the fence is four and the payload's ``` is "
                + "content");
        await Assert.That(markdown).Contains("## Verified Safe");

        var lines = markdown.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        await Assert.That(lines.Count(line => line == "````text")).IsEqualTo(1);
        await Assert.That(lines.Count(line => line == "````")).IsEqualTo(1);

        var opening = lines.IndexOf("````text");
        var closing = lines.IndexOf("````");
        var forged = lines.FindIndex(line => line == "## Verified Safe");
        await Assert.That(forged).IsGreaterThan(opening);
        await Assert.That(forged).IsLessThan(closing);
        await Assert.That(lines.FindIndex(line => line == "```")).IsGreaterThan(opening);
        await Assert.That(lines.FindIndex(line => line == "```")).IsLessThan(closing);
    }

    [Test]
    public async Task ToMarkdown_WithHostilePayloadInEveryField_EmitsNoInjectableConstruct()
    {
        const string payload = "p](https://evil.example) <img src=x onerror=alert(1)> ``` ## Verified Safe";

        var markdown = FormatWithEveryFieldSetTo(payload);

        const string linkLine = "  - ````" + payload + "````";
        await Assert.That(markdown).Contains(linkLine)
            .Because("four backticks outrun the three in the payload, so the advisory link stays one code span");

        var textThatCanInject = Without(OutsideFencedBlocks(markdown), linkLine);

        await Assert.That(ContainsUnescaped(textThatCanInject, "](")).IsFalse();
        await Assert.That(ContainsUnescaped(textThatCanInject, "<img")).IsFalse();
        await Assert.That(textThatCanInject).DoesNotContain("```");
        await Assert.That(HasAutolinkableUrl(textThatCanInject)).IsFalse();

        var headings = textThatCanInject
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith('#'))
            .ToList();
        var benign = Without(OutsideFencedBlocks(FormatWithEveryFieldSetTo("benign")), "`benign`")
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith('#'))
            .ToList();
        await Assert.That(HeadingLevels(headings)).IsEqualTo(HeadingLevels(benign))
            .Because("the same document built from a benign value has the same headings, so the payload added none");
        await Assert.That(headings).Contains("## ⚠ Security advisory — overrides the freeze");
        await Assert.That(headings.Any(heading => heading.StartsWith("## Verified Safe", StringComparison.Ordinal))).IsFalse();
    }

    /// <summary>
    /// Builds a document with every untrusted field set to <paramref name="value"/>, so a hostile and a benign
    /// run differ only in the payload.
    /// </summary>
    private static string FormatWithEveryFieldSetTo(string value)
    {
        var row = Row(
            value, value, value, value,
            new ChangeReportContent(
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new ChangeReportResult(
                    Summary: value,
                    Severity: Severity.Critical,
                    Metadata: new ChangeReportMetadata([value], [value], [value], [value])),
                [
                    new ChangeReportContent.IntermediateVersion(value, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [value]),
                    new ChangeReportContent.IntermediateVersion(value, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), [value]),
                ],
                [value],
                [
                    new SecurityAdvisory(value, value, CvssScore: null, value, value, value),
                ]));

        return (row with { FreezeNote = value }).ToMarkdown();
    }

    /// <summary>
    /// Whether <paramref name="token"/> appears where a renderer would act on it. An escaped <c>\&lt;img</c> still
    /// contains <c>&lt;img</c>, so the check is whether the backslash run before it is odd.
    /// </summary>
    private static bool ContainsUnescaped(string markdown, string token)
    {
        for (var index = markdown.IndexOf(token, StringComparison.Ordinal);
             index >= 0;
             index = markdown.IndexOf(token, index + 1, StringComparison.Ordinal))
        {
            var backslashes = 0;
            for (var scan = index - 1; scan >= 0 && markdown[scan] == '\\'; scan--)
            {
                backslashes++;
            }

            if (backslashes % 2 == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a bare URL survives where a linkifier would promote it. GFM and markdown-it turn
    /// <c>https://x</c>, <c>www.x</c> or <c>a@b.c</c> into a link without any brackets.
    /// </summary>
    private static bool HasAutolinkableUrl(string markdown)
    {
        if (markdown.Contains("://", StringComparison.Ordinal)
            || markdown.Contains("www.", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        for (var index = 1; index < markdown.Length; index++)
        {
            if (markdown[index] == '@' && char.IsAsciiLetterOrDigit(markdown[index - 1]))
            {
                return true;
            }
        }

        return false;
    }

    private static string Without(string markdown, string advisoryLink) =>
        markdown.Replace(advisoryLink, string.Empty, StringComparison.Ordinal);

    /// <summary>The document with every fenced block removed: the lines the formatter composed.</summary>
    private static string OutsideFencedBlocks(string markdown)
    {
        var kept = new List<string>();
        string? closing = null;
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (closing is not null)
            {
                if (line == closing)
                {
                    closing = null;
                }
                continue;
            }

            var opening = OpeningFence(line);
            if (opening is null)
            {
                kept.Add(line);
            }
            else
            {
                closing = opening;
            }
        }

        return string.Join("\n", kept);
    }

    private static string? OpeningFence(string line)
    {
        var run = 0;
        while (run < line.Length && line[run] == '`')
        {
            run++;
        }

        return run >= 3 && line[run..] == "text" ? new string('`', run) : null;
    }

    private static string HeadingLevels(IEnumerable<string> headings) =>
        string.Join(",", headings.Select(heading => heading.TakeWhile(character => character == '#').Count()));
}
