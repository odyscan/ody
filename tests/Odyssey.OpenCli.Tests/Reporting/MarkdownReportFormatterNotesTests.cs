using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownReportFormatterNotesTests
{
    /// <summary>A version with no notes says why, or it reads the same as a release that had none.</summary>
    [Test]
    public async Task ToMarkdown_WithAVersionThatHasNoNotes_SaysWhy()
    {
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "1.1.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [])
            {
                NoNotesReason = "github-releases: rate-limited; changelog: returned nothing",
            },
            new ChangeReportContent.IntermediateVersion(
                "1.2.0", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), ["fix: null guard."]),
        };

        var markdown = Row(
            "nuget", "TUnit", "1.0.0", "1.2.0",
            new ChangeReportContent(
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                Report("Severity: Low", Severity.Low),
                intermediates,
                [],
                [])).ToMarkdown();

        await Assert.That(markdown)
            .Contains("No release notes. github-releases: rate-limited; changelog: returned nothing.");
        await Assert.That(Occurrences(markdown, "No release notes.")).IsEqualTo(1);
    }

    /// <summary>A one-version upgrade has no versions section, so the reason sits with the header.</summary>
    [Test]
    public async Task ToMarkdown_WithASingleVersionThatHasNoNotes_SaysWhy()
    {
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "1.1.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [])
            {
                NoNotesReason = "github-releases: rate-limited",
            },
        };

        var markdown = Row(
            "nuget", "TUnit", "1.0.0", "1.1.0",
            new ChangeReportContent(
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Report("Severity: Low", Severity.Low),
                intermediates,
                [],
                [])).ToMarkdown();

        await Assert.That(markdown).Contains("No release notes. github-releases: rate-limited.");
        await Assert.That(Occurrences(markdown, "No release notes.")).IsEqualTo(1);
    }

    /// <summary>
    /// A publisher that stamps a constant <c>PackageReleaseNotes</c> into every package sends the same text with
    /// every version. Printing it each time buries the notes that differ.
    /// </summary>
    [Test]
    public async Task ToMarkdown_WithTheSameExcerptOnSeveralVersions_RendersItOnce()
    {
        const string blurb = "FluentValidation 10 is a major release. Please read the upgrade guide.";

        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "10.3.2", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [blurb]),
            new ChangeReportContent.IntermediateVersion(
                "10.3.3", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), [blurb]),
            new ChangeReportContent.IntermediateVersion(
                "10.3.4", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), [blurb, "fix: null guard."]),
        };

        var markdown = Row(
            "nuget", "FluentValidation", "10.3.1", "10.3.4",
            new ChangeReportContent(
                new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                Report("Severity: Low", Severity.Low),
                intermediates,
                [],
                [])).ToMarkdown();

        await Assert.That(Occurrences(markdown, blurb)).IsEqualTo(1);

        await Assert.That(markdown).Contains("### 10.3.3")
            .Because("the repeat is dropped, not the version it sat on");
        await Assert.That(markdown).Contains("fix: null guard.");
    }

    /// <summary>
    /// The dedup must keep every distinct text, including two sources for one version: a changelog section and a
    /// published release describe the same release differently.
    /// </summary>
    [Test]
    public async Task ToMarkdown_WithDistinctExcerpts_RendersEveryOne()
    {
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "1.0.0",
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                ["from the changelog section", "from the published release"]),
            new ChangeReportContent.IntermediateVersion(
                "2.0.0",
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                ["a later note"]),
        };

        var markdown = Row(
            "npm", "left-pad", "0.9.0", "2.0.0",
            new ChangeReportContent(
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                Report("Severity: Low", Severity.Low),
                intermediates,
                [],
                [])).ToMarkdown();

        await Assert.That(Occurrences(markdown, "from the changelog section")).IsEqualTo(1);
        await Assert.That(Occurrences(markdown, "from the published release")).IsEqualTo(1);
        await Assert.That(Occurrences(markdown, "a later note")).IsEqualTo(1);
    }

    /// <summary>A source that answered with a whole web page once produced a 61 MB report.</summary>
    [Test]
    public async Task ToMarkdown_WithAnExcerptOverTheCap_TruncatesItAndSaysSo()
    {
        var huge = new string('x', MarkdownReportFormatter.MaxExcerptChars - 1) + "😀" + new string('y', 10_000);
        var intermediates = new[]
        {
            new ChangeReportContent.IntermediateVersion(
                "1.0.1", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [huge]),
            new ChangeReportContent.IntermediateVersion(
                "1.0.2", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), ["short note"]),
        };

        var markdown = Row(
            "nuget", "Pkg", "1.0.0", "1.0.2",
            new ChangeReportContent(
                new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                Report("Severity: Low", Severity.Low),
                intermediates,
                [],
                [])).ToMarkdown();

        var kept = new string('x', MarkdownReportFormatter.MaxExcerptChars - 1);
        await Assert.That(markdown).Contains($"{kept}\n… truncated, {huge.Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} characters in total");
        await Assert.That(markdown).DoesNotContain("😀")
            .Because("the astral character straddles the cap, so the cut backs off rather than emit half of it");
        await Assert.That(markdown).DoesNotContain("yyy");
        await Assert.That(markdown).Contains("short note");
    }

    private static int Occurrences(string markdown, string text)
    {
        var count = 0;
        for (var index = markdown.IndexOf(text, StringComparison.Ordinal);
             index >= 0;
             index = markdown.IndexOf(text, index + text.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
