using System.Globalization;
using System.Text;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Digest;
using Odyssey.Reporting.Formatting;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Formats a <see cref="ChangeReportResult"/> into a Markdown document.</summary>
/// <remarks>
/// Nothing that reaches this formatter is trusted, so every value is escaped through
/// <see cref="MarkdownEscapeExtensions"/>. Changelog excerpts are fenced instead of escaped.
/// </remarks>
internal static class MarkdownReportFormatter
{
    extension(ChangeReportRecord report)
    {
        /// <summary>
        /// Renders a stored change report to Markdown. <paramref name="headingLevel"/> is the depth of the
        /// report's title, so a document that embeds several reports under its own H1 renders each at 2.
        /// </summary>
        public string ToMarkdown(int headingLevel = 1) => Format(report, headingLevel);

        /// <summary>
        /// Renders the report's digest: the same header and findings, then each change with its version and counts
        /// for the rest, instead of every version's notes.
        /// </summary>
        public string ToDigestMarkdown(int headingLevel = 1) => FormatDigest(report, headingLevel);
    }

    /// <summary>
    /// Bound on one excerpt as rendered. A source that answered with a whole web page once produced a
    /// 61 MB report.
    /// </summary>
    internal const int MaxExcerptChars = 32 * 1024;

    private const int MarkdownDeepestHeading = 6;

    private const int HeadingsBelowTitle = 2;

    private const int MaxHeadingLevel = MarkdownDeepestHeading - HeadingsBelowTitle;

    private static readonly DateTime NoReleaseDate = DateTime.MinValue;

    /// <summary>
    /// Each section is written only when it has an entry, so a minor upgrade with nothing to note is just a
    /// header and a summary.
    /// </summary>
    private static string Format(ChangeReportRecord row, int headingLevel)
    {
        var sb = Top(row, headingLevel);
        var (sectionLevel, report) = (headingLevel + 1, row.Content.Report);
        AppendIntermediateVersionsSection(sb, sectionLevel, row.Content.IntermediateVersions);
        AppendBulletSection(sb, sectionLevel, "Breaking changes", report.Metadata.BreakingChanges);
        AppendBulletSection(sb, sectionLevel, "Deprecations", report.Metadata.Deprecations);
        AppendBulletSection(sb, sectionLevel, "Compatibility notes", report.Metadata.CompatibilityNotes);
        AppendBulletSection(sb, sectionLevel, "New features", report.Metadata.NewFeatures);
        AppendBulletSection(sb, sectionLevel, "Migration steps", report.Metadata.MigrationSteps);

        return sb.ToString();
    }

    private static string FormatDigest(ChangeReportRecord row, int headingLevel)
    {
        var sb = Top(row, headingLevel);
        var digest = row.Digest();
        var sectionLevel = headingLevel + 1;
        AppendDigestSection(sb, sectionLevel, "Breaking changes", digest.BreakingChanges);
        AppendDigestSection(sb, sectionLevel, "Deprecations", digest.Deprecations);
        AppendDigestSection(sb, sectionLevel, "Compatibility notes", digest.CompatibilityNotes);

        string[] counts = [.. new[] { VersionCounts(digest), LeftOut(row, digest) }.Where(line => line.Length > 0)];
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

    private static string LeftOut(ChangeReportRecord row, ReportDigest digest)
    {
        string[] leftOut =
        [
            .. digest.MoreBreakingChanges > 0 ? [Plural(digest.MoreBreakingChanges, "breaking change")] : Array.Empty<string>(),
            .. digest.MoreChanges > digest.MoreBreakingChanges
                ? [Plural(digest.MoreChanges - digest.MoreBreakingChanges, "other change")]
                : Array.Empty<string>(),
            .. digest.NewFeatures > 0 ? [Plural(digest.NewFeatures, "new feature")] : Array.Empty<string>(),
            .. digest.MigrationSteps > 0 ? [Plural(digest.MigrationSteps, "migration step")] : Array.Empty<string>(),
        ];
        return leftOut.Length == 0
            ? string.Empty
            : $"Left out: {string.Join(", ", leftOut)}. Full report: "
                + $"ody report show --full -e {row.Ecosystem} -i {row.Identifier}".ToMarkdownCodeSpan();
    }

    private static void AppendDigestSection(StringBuilder sb, int level, string title, IReadOnlyList<DigestEntry> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.Append(Heading(level)).AppendLine(title);
        foreach (var entry in entries)
        {
            sb.Append("- ").Append(entry.Version.EscapeMarkdownInline()).Append(": ")
              .AppendLine(entry.Text.EscapeMarkdownInline());
        }
    }

    /// <summary>Empty for a one-version upgrade, whose header already says whether it has notes.</summary>
    private static string VersionCounts(ReportDigest digest)
    {
        if (digest.Versions < 2)
        {
            return string.Empty;
        }

        var counts = $"{Plural(digest.Versions, "version")}, {digest.VersionsWithNotes} with notes.";
        return digest.NotesGaps.Count == 0
            ? counts
            : $"{counts} Without notes: {string.Join(", ", digest.NotesGaps.Select(g => $"{g.Versions} {g.Reason.EscapeMarkdownInline()}"))}.";
    }

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>What both views open with: the header, the findings and the summary.</summary>
    private static StringBuilder Top(ChangeReportRecord row, int headingLevel)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(row.Ecosystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(row.Identifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(row.FromVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(row.ToVersion);
        ArgumentOutOfRangeException.ThrowIfLessThan(headingLevel, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headingLevel, MaxHeadingLevel);
        var (content, report) = (row.Content, row.Content.Report);

        var sb = new StringBuilder();
        sb.Append(Heading(headingLevel))
          .Append(row.Ecosystem.EscapeMarkdownInline())
          .Append(MarkdownReportHeader.EcosystemSeparator)
          .Append(row.Identifier.EscapeMarkdownInline())
          .Append(MarkdownReportHeader.PackageVersionSeparator)
          .Append(row.FromVersion.EscapeMarkdownInline())
          .Append(MarkdownReportHeader.VersionSeparator)
          .Append(row.ToVersion.EscapeMarkdownInline())
          .AppendLine();
        sb.AppendLine();
        sb.Append("**Severity:** ").Append(report.Severity).AppendLine();
        AppendReleased(sb, content.ReleasedAt);
        if (content.IntermediateVersions is [var onlyVersion])
        {
            AppendNotesUrl(sb, onlyVersion);
            AppendNoNotesReason(sb, onlyVersion);
        }
        if (content.ManifestPaths is { Count: > 0 })
        {
            sb.Append(row.IsTransitive ? "**Resolved in:** " : "**Declared in:** ")
              .Append(string.Join(", ", content.ManifestPaths.Select(path => path.EscapeMarkdownInline())))
              .AppendLine();
        }
        if (!string.IsNullOrEmpty(row.FreezeNote))
        {
            sb.Append("**Frozen:** ").Append(row.FreezeNote.EscapeMarkdownInline()).AppendLine();
        }
        if (report.Metadata.LicenseChange is { } license)
        {
            sb.Append("**License:** ").Append(license.From.EscapeMarkdownInline())
              .Append(" → ").Append(license.To.EscapeMarkdownInline()).AppendLine();
        }
        sb.AppendLine();

        var sectionLevel = headingLevel + 1;
        AppendSecurityAdvisorySection(sb, sectionLevel, content.SecurityAdvisories, row.IsTransitive);
        AppendRegistryStandingSection(sb, sectionLevel, content.Standing, row.FromVersion);

        sb.AppendLine(report.Summary.EscapeMarkdownInline());

        if (row.IsTransitive)
        {
            AppendTransitiveFixSection(sb, sectionLevel, row.Identifier, content.ManifestPaths);
        }

        return sb;
    }

    private static void AppendTransitiveFixSection(
        StringBuilder sb, int level, string packageName, IReadOnlyList<string> lockFiles)
    {
        var fixes = TransitiveFix.For(lockFiles);
        if (fixes.Count == 0)
        {
            return;
        }

        var name = packageName.EscapeMarkdownInline();
        string Each(Func<TransitiveFix, string> step) =>
            string.Join("; ", fixes.Select(fix => string.Format(CultureInfo.InvariantCulture, step(fix), name)));

        sb.AppendLine();
        sb.Append(Heading(level)).AppendLine("How to fix");
        sb.AppendLine();
        sb.AppendLine("No manifest names this version; it changes when the lock file is resolved again. In order:");
        sb.AppendLine();
        sb.Append("1. Resolve the lock file again within the current ranges: ").Append(Each(f => f.Reresolve)).AppendLine(".");
        sb.Append("2. If the fixed version is outside those ranges, pin it: ").Append(Each(f => f.Override)).AppendLine(".");
        sb.Append("3. Otherwise find the dependency that pulls it in (").Append(Each(f => f.Why)).AppendLine(") and upgrade that.");
    }

    private static string Heading(int level) => new string('#', level) + " ";

    private static void AppendReleased(StringBuilder sb, DateTime releasedAt)
    {
        if (releasedAt != NoReleaseDate)
        {
            sb.Append("Released: ").Append(releasedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).AppendLine();
        }
    }

    private static void AppendBulletSection(StringBuilder sb, int level, string title, IReadOnlyList<string>? items)
    {
        if (items is null || items.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.Append(Heading(level)).AppendLine(title);
        foreach (var item in items)
        {
            sb.Append("- ").AppendLine(item.EscapeMarkdownInline());
        }
    }

    private static void AppendSecurityAdvisorySection(
        StringBuilder sb, int level, IReadOnlyList<SecurityAdvisory>? advisories, bool transitive)
    {
        if (advisories is null || advisories.Count == 0)
        {
            return;
        }

        sb.Append(Heading(level)).AppendLine(transitive ? "⚠ Security advisory" : "⚠ Security advisory — overrides the freeze");
        sb.AppendLine();
        foreach (var advisory in advisories)
        {
            var severity = string.IsNullOrEmpty(advisory.Severity)
                ? "severity unknown"
                : advisory.Severity.EscapeMarkdownInline();

            if (advisory.CvssScore is double cvssScore)
            {
                severity += FormattableString.Invariant($", CVSS {cvssScore:0.0}");
            }

            sb.Append("- **").Append(advisory.Id.EscapeMarkdownInline()).Append("** (").Append(severity).Append(')');
            if (!string.IsNullOrEmpty(advisory.Summary))
            {
                sb.Append(" — ").Append(advisory.Summary.EscapeMarkdownInline());
            }
            sb.AppendLine();

            sb.Append("  - ").AppendLine(
                string.IsNullOrEmpty(advisory.FixedVersion)
                    ? "No fix version reported."
                    : $"Fixed in: {advisory.FixedVersion.EscapeMarkdownInline()}");

            if (!string.IsNullOrWhiteSpace(advisory.Url))
            {
                sb.Append("  - ").AppendLine(advisory.Url.ToMarkdownCodeSpan());
            }
        }
        sb.AppendLine();
    }

    private static void AppendRegistryStandingSection(StringBuilder sb, int level, RegistryStanding? standing, string version)
    {
        if (standing is not { } stated
            || RegistryStandingGrade.Sentence(stated, version.EscapeMarkdownInline()) is not { } sentence)
        {
            return;
        }

        sb.Append(Heading(level))
          .Append(RegistryStandingGrade.Band(stated) == ReportBand.Critical ? "⚠ Registry standing — version " : "Registry standing — version ")
          .AppendLine(stated.Word);
        sb.AppendLine();
        sb.AppendLine(sentence);
        sb.AppendLine();
    }

    private static void AppendNotesUrl(StringBuilder sb, ChangeReportContent.IntermediateVersion version)
    {
        if (version.NotesUrl.Length > 0)
        {
            sb.Append("Release notes: ").AppendLine(version.NotesUrl.ToMarkdownCodeSpan());
        }
    }

    private static void AppendNoNotesReason(StringBuilder sb, ChangeReportContent.IntermediateVersion version)
    {
        if (version.NoNotesReason.Length > 0 && version.ChangelogExcerpts.All(string.IsNullOrWhiteSpace))
        {
            sb.Append("No release notes. ").Append(version.NoNotesReason.EscapeMarkdownInline()).AppendLine(".");
        }
    }

    private static void AppendIntermediateVersionsSection(
        StringBuilder sb,
        int level,
        IReadOnlyList<ChangeReportContent.IntermediateVersion>? versions)
    {
        if (versions is null || versions.Count < 2)
        {
            return;
        }

        sb.AppendLine();
        sb.Append(Heading(level)).AppendLine("Versions in this upgrade");
        var versionHeading = Heading(level + 1);

        var rendered = new HashSet<string>(StringComparer.Ordinal);

        foreach (var version in versions)
        {
            sb.Append(versionHeading).AppendLine(version.VersionString.EscapeMarkdownInline());
            AppendReleased(sb, version.ReleasedAt);
            AppendNotesUrl(sb, version);
            AppendNoNotesReason(sb, version);
            foreach (var excerpt in version.ChangelogExcerpts)
            {
                if (string.IsNullOrWhiteSpace(excerpt))
                {
                    continue;
                }
                var text = excerpt.TrimEnd();
                if (text.Length > MaxExcerptChars)
                {
                    text = $"{text.Truncated(MaxExcerptChars)}\n… truncated, {text.Length.ToString("N0", CultureInfo.InvariantCulture)} characters in total";
                }
                if (!rendered.Add(text))
                {
                    continue;
                }
                sb.AppendLine();
                sb.AppendLine(text.ToFencedMarkdownBlock());
            }
            sb.AppendLine();
        }
    }
}
