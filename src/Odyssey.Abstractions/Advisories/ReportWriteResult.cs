namespace Odyssey.Abstractions.Advisories;

/// <summary>The counts from writing reports, so the scan summary never hides a suppression.</summary>
/// <remarks>
/// Only this assembly can build one, so no caller can count one integration as both written and suppressed.
/// </remarks>
public sealed record ReportWriteResult
{
    internal ReportWriteResult(int written, int suppressed, int overrides, int notChecked, int vulnerable = 0)
    {
        Written = written;
        Suppressed = suppressed;
        Overrides = overrides;
        NotChecked = notChecked;
        Vulnerable = vulnerable;
    }

    /// <summary>Reports written where users act on them: updates plus overrides.</summary>
    public int Written { get; }

    /// <summary>Reports held back because their integration is frozen and unaffected.</summary>
    public int Suppressed { get; }

    /// <summary>
    /// Freezes pierced this run. Can exceed <see cref="Written"/>, since a re-scan counts an override that
    /// already stands without writing it again.
    /// </summary>
    public int Overrides { get; }

    /// <summary>
    /// Integrations whose advisory lookup could not run. The caller must report this, not assume clean.
    /// </summary>
    public int NotChecked { get; }

    /// <summary>
    /// Reports showing a security advisory this run. Not a subset of <see cref="Overrides"/>, or the other
    /// way round: a removed version pierces a freeze with no advisory.
    /// </summary>
    public int Vulnerable { get; }

    /// <summary>
    /// Open reports users act on that say something new: a new advisory, or what an earlier run could not read.
    /// </summary>
    public int Updated { get; private init; }

    public static readonly ReportWriteResult None = new(0, 0, 0, 0);

    /// <summary>One open report updated in place, so not counted as written.</summary>
    public static readonly ReportWriteResult UpdatedOnly = new(0, 0, 0, 0) { Updated = 1 };

    /// <summary>Adds two results. Kept on the record, the one place sure to change when a counter is added.</summary>
    public static ReportWriteResult operator +(ReportWriteResult a, ReportWriteResult b) =>
        new(a.Written + b.Written,
            a.Suppressed + b.Suppressed,
            a.Overrides + b.Overrides,
            a.NotChecked + b.NotChecked,
            a.Vulnerable + b.Vulnerable)
        {
            Updated = a.Updated + b.Updated,
        };

    /// <summary>
    /// The same result less <paramref name="dropped"/> writes that lost a duplicate race. Clamped, not
    /// checked, because the caller has already saved; it logs the gap.
    /// </summary>
    public ReportWriteResult MinusDroppedWrites(int dropped) =>
        new(Written - Math.Clamp(dropped, 0, Written), Suppressed, Overrides, NotChecked, Vulnerable)
        {
            Updated = Updated,
        };

    /// <summary>One report written with no freeze involved. An unavailable check is still counted beside it.</summary>
    internal static ReportWriteResult SurfacedUpdate(bool notVulnChecked) => new(1, 0, 0, notVulnChecked ? 1 : 0);

    /// <summary>One frozen report held back.</summary>
    internal static ReportWriteResult Suppress(bool notVulnChecked) => new(0, 1, 0, notVulnChecked ? 1 : 0);

    /// <summary>One integration that could not be checked and has no report to carry that.</summary>
    internal static readonly ReportWriteResult NotCheckedOnly = new(0, 0, 0, 1);

    /// <summary>
    /// One pierced freeze. <paramref name="created"/> is false when the report already stood, so it is not counted as
    /// written again. <paramref name="vulnerable"/> means an advisory pierced it rather than a registry standing; only
    /// a standing-pierced freeze can set <paramref name="notVulnChecked"/>, since a found advisory proves its lookup
    /// ran.
    /// </summary>
    internal static ReportWriteResult Override(bool created, bool vulnerable, bool notVulnChecked = false) =>
        new(created ? 1 : 0, 0, 1, notVulnChecked ? 1 : 0, vulnerable ? 1 : 0);

    /// <summary>
    /// An advisory on a package that is not frozen. <paramref name="created"/> is false when the report
    /// already stood, so <see cref="Written"/> is not counted again.
    /// </summary>
    internal static ReportWriteResult FloatingVulnerable(bool created) => new(created ? 1 : 0, 0, 0, 0, vulnerable: 1);
}
