using System.Text;
using Odyssey.Abstractions.Scanner;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Digest;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// Draws a report's <see cref="ReportDigest"/> as Markdown, under the same header and findings as the full report.
/// Every value is escaped, as in <see cref="MarkdownReportFormatter"/>.
/// </summary>
internal static class MarkdownDigestFormatter
{
    public static string Format(ChangeReportRecord row, int headingLevel, string? showFull)
    {
        var sb = MarkdownReportFormatter.Top(row, headingLevel);
        var digest = row.Digest();
        var sectionLevel = headingLevel + 1;
        AppendGuides(sb, sectionLevel, digest.MigrationGuides);
        AppendSection(sb, sectionLevel, "Breaking changes", digest.BreakingChanges);
        sb.AppendRemovedApis(sectionLevel, row.Content.Report.Metadata.RemovedApis);
        AppendSection(sb, sectionLevel, "Deprecations", digest.Deprecations);
        AppendSection(sb, sectionLevel, "Compatibility notes", digest.CompatibilityNotes);
        sb.AppendUnresolved(sectionLevel, row);

        string[] counts = [.. new[] { VersionCounts(digest), LeftOut(row, digest, showFull) }.OfType<string>()];
        if (counts.Length > 0)
        {
            sb.AppendLine();
            foreach (var line in counts)
            {
                sb.AppendLine(line);
            }
        }

        return sb.ToString();
    }

    private static void AppendGuides(StringBuilder sb, int level, IReadOnlyList<MigrationGuide> guides)
    {
        if (guides.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.Append(MarkdownReportFormatter.Heading(level)).AppendLine("Migration guides");
        foreach (var guide in guides)
        {
            sb.Append("- ").AppendLine(guide.ToMarkdown());
        }
    }

    private static void AppendSection(StringBuilder sb, int level, string title, IReadOnlyList<DigestEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.Append(MarkdownReportFormatter.Heading(level)).AppendLine(title);
        foreach (var entry in entries)
        {
            sb.Append("- ").Append(entry.Version.EscapeMarkdownInline()).Append(": ")
              .AppendLine(entry.Text.EscapeMarkdownInline());
        }
    }

    /// <summary>Null for a one-version upgrade, whose header already says whether it has notes.</summary>
    private static string? VersionCounts(ReportDigest digest)
    {
        if (digest.Versions < 2)
        {
            return null;
        }

        var counts = $"{Counted.Of(digest.Versions, "version")}, {digest.VersionsWithNotes} with notes.";
        return digest.NotesGaps.Count == 0
            ? counts
            : $"{counts} Without notes: {string.Join(", ", digest.NotesGaps.Select(g => $"{g.Versions} {g.Reason.EscapeMarkdownInline()}"))}.";
    }

    private static string? LeftOut(ChangeReportRecord row, ReportDigest digest, string? showFull)
    {
        string[] leftOut =
        [
            .. new[]
            {
                Counted.IfAny(digest.MoreBreakingChanges, "breaking change"),
                Counted.IfAny(digest.MoreChanges - digest.MoreBreakingChanges, "other change"),
                Counted.IfAny(digest.NewFeatures, "new feature"),
                Counted.IfAny(digest.MigrationSteps, "migration step"),
            }.OfType<string>(),
        ];
        return leftOut.Length == 0 ? null : $"Left out: {string.Join(", ", leftOut)}. {FullReport(row, showFull)}";
    }

    private static string FullReport(ChangeReportRecord row, string? showFull) => (row.TypedPackage, showFull) switch
    {
        (null, _) => $"No command for the full report: {ChangeReportRecord.UnsafeToType}.",
        (_, null) => $"No command for the full report: {OutputContext.UnsafePath}.",
        var (package, command) => $"Full report: {$"{command} {package}".ToMarkdownCodeSpan()}",
    };
}
