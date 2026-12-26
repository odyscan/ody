using System.Globalization;
using System.Text;
using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Formatting;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Writes the "Not found" section: what the report lacks, and where to look for it.</summary>
internal static class MarkdownUnresolvedExtensions
{
    internal const int MaxLinks = 5;

    internal const int MaxMajors = 10;

    extension(StringBuilder sb)
    {
        /// <summary>Writes nothing when nothing is missing.</summary>
        public void AppendUnresolved(int level, ChangeReportRecord row)
        {
            if (UnresolvedUpgrade.Of(row) is not { } unresolved)
            {
                return;
            }

            sb.AppendLine();
            sb.Append(MarkdownReportFormatter.Heading(level)).AppendLine("Not found");
            if (unresolved.VersionsWithoutNotes.Count > 0)
            {
                var versions = row.Content.IntermediateVersions.Count;
                sb.Append("- Release notes: none found")
                  .AppendLine(versions == 1 ? "" : $" for {unresolved.VersionsWithoutNotes.Count} of {versions} versions");
            }

            if (unresolved.MajorsWithoutGuide.Count > 0)
            {
                var more = unresolved.MajorsWithoutGuide.Count - MaxMajors;
                sb.Append("- Migration guide: none found for major ")
                  .AppendJoin(", ", unresolved.MajorsWithoutGuide.Take(MaxMajors))
                  .AppendLine(more > 0 ? $" and {more} more" : "");
            }

            foreach (var url in unresolved.CandidateUrls.Take(MaxLinks))
            {
                sb.Append("- Look in: ").AppendLine(url.ToMarkdownCodeSpan());
            }

            if (unresolved.CandidateUrls.Count > MaxLinks)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- and {Counted.Of(unresolved.CandidateUrls.Count - MaxLinks, "more link")}, all in --json");
            }
        }
    }
}
