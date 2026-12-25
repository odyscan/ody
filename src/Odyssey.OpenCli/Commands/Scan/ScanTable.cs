using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The scan summary's table: the integrations that need action, worst first, and counts for the rest. A failed
/// scan, an advisory, a known breaking change or a removed version needs action; a breaking bump alone grades up to High,
/// so severity orders the rows but does not choose them.
/// </summary>
internal sealed record ScanTable(
    IReadOnlyList<ScanIntegrationResult> Rows,
    int MoreRows,
    int MoreFailed,
    int Upgrades,
    int Frozen,
    int Notices,
    int UpToDate)
{
    /// <summary>Rows in the table, so the summary stays under 40 lines whatever the number of packages.</summary>
    public const int MaxRows = 15;

    /// <summary>Every integration as a row when the open reports are unknown, since nothing can be ruled out.</summary>
    public static ScanTable From(ScanOutcome outcome)
    {
        if (outcome.OpenReports is null)
        {
            return new ScanTable([.. outcome.OrderedResults], 0, 0, 0, 0, 0, 0);
        }

        var reports = outcome.OpenReports.Where(r => r.IntegrationId is not null).ToLookup(r => r.IntegrationId!.Value);
        var sorted = outcome.OrderedResults.Select(result => new Sorted(result, [.. reports[result.Entry.Id]])).ToList();
        var actionable = sorted
            .Where(s => s.NeedsAction)
            .OrderByDescending(s => s.Result.IsFailed)
            .ThenByDescending(s => s.WorstSeverity)
            .Select(s => s.Result)
            .ToList();
        var rest = sorted.Where(s => !s.NeedsAction).ToList();
        var hidden = actionable.Skip(MaxRows).ToList();

        return new ScanTable(
            [.. actionable.Take(MaxRows)],
            hidden.Count,
            hidden.Count(r => r.IsFailed),
            rest.Count(s => s.Kind == RestKind.Upgrade),
            rest.Count(s => s.Kind == RestKind.Frozen),
            rest.Count(s => s.Kind == RestKind.Notice),
            rest.Count(s => s.Kind == RestKind.UpToDate));
    }

    private enum RestKind
    {
        Upgrade,
        Frozen,
        Notice,
        UpToDate,
    }

    /// <summary>One integration with its open reports, read once.</summary>
    private sealed record Sorted(ScanIntegrationResult Result, IReadOnlyList<ChangeReportRecord> Reports)
    {
        private IEnumerable<ChangeReportRecord> Active => Reports.Where(r => !r.IsSuppressed);

        public bool NeedsAction =>
            Result.IsFailed
            || Result.Vulnerable > 0
            || Active.Any(r => r.CarriesAdvisory
                || r.Content.Report.Metadata.BreakingChanges.Length > 0
                || r.Content.Report.Metadata.RemovedApis.Length > 0
                || RegistryStandingGrade.Band(r.Content.Standing) == ReportBand.Critical);

        public Odyssey.Reporting.Models.Severity WorstSeverity =>
            Active.Select(r => r.Content.Report.Severity).DefaultIfEmpty().Max();

        public RestKind Kind =>
            Active.Any(r => !r.IsCurrentVersionReport) ? RestKind.Upgrade
            : Reports.Any(r => r.IsSuppressed && !r.IsCurrentVersionReport) ? RestKind.Frozen
            : Active.Any() ? RestKind.Notice
            : RestKind.UpToDate;
    }
}
