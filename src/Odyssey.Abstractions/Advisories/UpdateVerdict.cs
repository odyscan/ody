namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// How an update report is placed. Made only by <see cref="FreezeSuppressionPolicy.GradeUpdate"/>. A
/// registry standing never affects it.
/// </summary>
public sealed class UpdateVerdict
{
    private readonly CurrentVersionVerdict _verdict;

    internal UpdateVerdict(CurrentVersionVerdict verdict) => _verdict = verdict;

    /// <summary>Where the update report goes: surfaced, freeze-suppressed, or piercing the freeze.</summary>
    public ReportDisposition Disposition => _verdict.Disposition;

    /// <summary>Whether the advisories affecting the version being moved off are stated on the report.</summary>
    internal bool SurfaceAdvisories => _verdict.SurfaceAdvisories;

    /// <summary>Which advisories the update report states. Its writer grades it by that list.</summary>
    public StatedAdvisories StatedAdvisories => _verdict.StatedAdvisories;

    public bool IsSuppressed => _verdict.IsSuppressed;

    /// <summary>How the update counts in the scan summary.</summary>
    /// <param name="reportCreated">Whether this run created the row, rather than replacing one.</param>
    public ReportWriteResult Result(bool reportCreated) =>
        _verdict.Result(reportCreated, suppressionStands: true);
}
