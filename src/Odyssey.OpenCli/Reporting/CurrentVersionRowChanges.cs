using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Which open rows a current-version write re-grades, re-stamps or retires.</summary>
internal static class CurrentVersionRowChanges
{
    /// <summary>The update rows from <paramref name="gradedVersion"/> whose advisories or freeze moved, re-graded.</summary>
    /// <param name="inputs">The open rows, and this run's freeze and advisory check.</param>
    /// <param name="gradedVersion">The version the workspace runs.</param>
    /// <param name="noticeHasAdvisory">Whether this run's current-version notice states an advisory, which only lifts the freeze.</param>
    public static List<ChangeReportRecord> Regraded(
        ReportInputs inputs, string gradedVersion, bool noticeHasAdvisory) =>
        [.. inputs.Existing
            .Where(r => r.IsUpdateFrom(gradedVersion))
            .Select(r => RegradedOrNull(r, inputs, noticeHasAdvisory))
            .OfType<ChangeReportRecord>()];

    private static ChangeReportRecord? RegradedOrNull(ChangeReportRecord row, ReportInputs inputs, bool noticeHasAdvisory)
    {
        var restated = inputs.AdvisoryUnavailable ? null : row.Stating(inputs.Advisories);
        var refrozen = (restated ?? row).RegradedFor(inputs.Frozen, noticeHasAdvisory, inputs.AdvisoryUnavailable);
        return refrozen ?? restated;
    }

    /// <summary>
    /// <paramref name="existing"/> with each re-graded row in its place, matched by from and to version, since an
    /// integration's rows share ecosystem and identifier.
    /// </summary>
    /// <param name="existing">The open rows.</param>
    /// <param name="regraded">The re-graded rows, from <see cref="Regraded"/>.</param>
    public static IReadOnlyList<ChangeReportRecord> Replacing(
        IReadOnlyList<ChangeReportRecord> existing, IReadOnlyList<ChangeReportRecord> regraded)
    {
        var byKey = regraded.ToDictionary(r => (r.FromVersion, r.ToVersion));
        return [.. existing.Select(r => byKey.GetValueOrDefault((r.FromVersion, r.ToVersion), r))];
    }

    /// <summary>
    /// The current-version rows a clean check shows stale. A withdrawn advisory is cleared silently, never
    /// reported as resolved. <paramref name="gradedVersion"/> is the version the workspace runs, the only one whose
    /// deprecation was read.
    /// </summary>
    public static List<ChangeReportRecord> Withdrawn(
        IReadOnlyList<ChangeReportRecord> existing,
        ReportWriteContext context,
        string gradedVersion,
        CurrentVersionVerdict verdict) =>
        [.. existing
            .Where(r => r.IsCurrentVersionReport)
            .Where(r => r.IsStandingClearedBy(context.ConcludedStanding(r.FromVersion)))
            .Where(r => r.IsDeprecationClearedBy(gradedVersion, verdict))];

    /// <summary>The suppressed rows whose "not vuln-checked" note a clean check makes stale, re-stamped.</summary>
    /// <param name="suppressedRows">The open suppressed rows.</param>
    public static List<ChangeReportRecord> Restamped(IEnumerable<ChangeReportRecord> suppressedRows) =>
        [.. suppressedRows.Select(r => r.RestampedAfterCleanCheck()).OfType<ChangeReportRecord>()];

    /// <summary>
    /// The current-version rows whose standing came back to <c>offered</c> or whose deprecation was lifted. That is
    /// no evidence about advisories, so it needs no clean check. A row that also states an advisory stays.
    /// <paramref name="gradedVersion"/> is the version the workspace runs, the only one whose deprecation was read.
    /// </summary>
    public static List<ChangeReportRecord> Lifted(
        IReadOnlyList<ChangeReportRecord> existing,
        ReportWriteContext context,
        string gradedVersion,
        CurrentVersionVerdict verdict) =>
        [.. existing
            .Where(r => r.IsCurrentVersionReport)
            .Where(r => r.IsFindingClearedBy(context.ConcludedStanding(r.FromVersion), gradedVersion, verdict))];

    /// <summary>
    /// The older notices, and under an advisory the updates <see cref="Regraded"/> left suppressed, on other versions.
    /// </summary>
    /// <param name="existing">The open rows, re-graded.</param>
    /// <param name="notice">The current-version row this run writes.</param>
    /// <param name="verdict">The verdict the notice was written from.</param>
    public static List<ChangeReportRecord> SupersededByNotice(
        IReadOnlyList<ChangeReportRecord> existing, ChangeReportRecord notice, CurrentVersionVerdict verdict) =>
        [.. existing
            .Where(r => !r.HasSameKey(notice))
            .Where(r => r.IsCurrentVersionReport || (verdict.SurfaceAdvisories && r.IsSuppressed))];
}
