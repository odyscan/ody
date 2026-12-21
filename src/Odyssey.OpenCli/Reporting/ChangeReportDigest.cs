using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Digest;

namespace Odyssey.OpenCli.Reporting;

internal static class ChangeReportDigest
{
    extension(ChangeReportRecord report)
    {
        /// <summary>The stored report's digest, read from the notes each version kept.</summary>
        public ReportDigest Digest() =>
            ReportDigest.Build(
                report.Content.Report.Metadata,
                [.. report.Content.IntermediateVersions.Select(v => new DigestVersion(v.VersionString, v.ChangelogExcerpts, v.NoNotesReason))],
                report.Content.SecurityAdvisories,
                report.ToVersion) with
            {
                MigrationGuides = report.Content.MigrationGuides,
            };
    }
}
