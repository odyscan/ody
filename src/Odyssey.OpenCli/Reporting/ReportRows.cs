using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The pure pieces both report paths share: the scan's conclusion, the stated advisories, the current-version row.
/// </summary>
internal static class ReportRows
{
    public static IReadOnlyList<SecurityAdvisory> Picked(
        StatedAdvisories pick, IReadOnlyList<SecurityAdvisory> thisRun, IReadOnlyList<SecurityAdvisory> carried) =>
        pick switch
        {
            StatedAdvisories.ThisRun => thisRun,
            StatedAdvisories.Carried => carried,
            _ => [],
        };

    /// <summary>
    /// The row that grades a current version: its advisories, its registry standing when that is a finding,
    /// its deprecation, or any mix. Severity is the worse of the grades.
    /// </summary>
    public static ChangeReportRecord CurrentVersion(
        ReportInputs inputs, string version, IReadOnlyList<SecurityAdvisory> advisories, CurrentVersionVerdict verdict)
    {
        var standing = verdict.StandingFinding;
        var severity = verdict.GradedBy(advisories);

        var summary = CurrentVersionReportSummary.Build(
            version, advisories.Count > 0, standing, deprecation: verdict.Deprecation);
        return ChangeReportRecord.OnCurrentVersion(
                inputs.Entry.Id,
                inputs.Entry.Ecosystem,
                inputs.Entry.Identifier,
                version,
                new CurrentVersionContent(summary, severity, inputs.CurrentVersionPaths, advisories)
                {
                    Standing = standing,
                    Deprecation = verdict.Deprecation,
                })
            .WithFreeze(verdict.IsSuppressed, inputs.AdvisoryUnavailable);
    }
}
