namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// Everything one scan decides about one current version. Made only by
/// <see cref="FreezeSuppressionPolicy.GradeCurrentVersion"/>; a report writer applies it.
/// </summary>
public sealed class CurrentVersionVerdict
{
    private readonly bool _hasAdvisory;

    internal CurrentVersionVerdict(CurrentVersionFacts facts)
    {
        var carriesStatedAdvisory = facts.AdvisoryUnavailable && facts.HasStatedAdvisory;

        var rowKeepsStatedAdvisories = carriesStatedAdvisory && !facts.UpdateCarriedStatedAdvisories;
        var gradesAdvisory = !facts.AdvisoryAlreadyAccounted || rowKeepsStatedAdvisories;

        _hasAdvisory = (facts.HasAdvisory || carriesStatedAdvisory) && gradesAdvisory;
        StatedAdvisories = StatedFrom(facts, carriesStatedAdvisory, gradesAdvisory);
        NotVulnChecked = facts.AdvisoryUnavailable && gradesAdvisory;
        Standing = facts.ConcludedStanding ?? facts.StatedStanding;
        HasSunset = facts.HasSunset;
        Deprecation = facts.Deprecation;

        var piercesFreeze = _hasAdvisory || HasSunset || FreezeSuppressionPolicy.StandingPiercesFreeze(Standing);
        Disposition = FreezeSuppressionPolicy.Evaluate(facts.FrozenState, piercesFreeze);
        SurfaceAdvisories = FreezeSuppressionPolicy.ShouldSurfaceAdvisories(Disposition, _hasAdvisory);
        AdvisoryFindingMayRetire = !facts.AdvisoryUnavailable && gradesAdvisory;
    }

    private static StatedAdvisories StatedFrom(
        CurrentVersionFacts facts, bool carriesStatedAdvisory, bool gradesAdvisory) =>
        carriesStatedAdvisory ? StatedAdvisories.Carried
        : facts.HasAdvisory && gradesAdvisory ? StatedAdvisories.ThisRun
        : StatedAdvisories.None;

    /// <summary>Where the current-version report goes: surfaced, freeze-suppressed, or piercing the freeze.</summary>
    public ReportDisposition Disposition { get; }

    /// <summary>Whether the advisories affecting the current version are stated on the report.</summary>
    public bool SurfaceAdvisories { get; }

    /// <summary>Which advisories the report states. Its writer grades it by that list.</summary>
    public StatedAdvisories StatedAdvisories { get; }

    /// <summary>
    /// The registry standing to grade by: what this scan concluded, or what the open current-version report
    /// already states when the scan concluded nothing.
    /// </summary>
    public RegistryStanding? Standing { get; }

    /// <summary>
    /// <see cref="Standing"/> when it is a finding, otherwise null. A row stating <c>offered</c> would read
    /// as a standing report to every retirement rule.
    /// </summary>
    public RegistryStanding? StandingFinding =>
        RegistryStandingGrade.IsFinding(Standing) ? Standing : null;

    public bool HasStandingFinding => StandingFinding is not null;

    /// <summary>
    /// Whether a current-version report stands for this version after this run. A standing finding always
    /// takes a row, even under a freeze, so a later removal re-grades it.
    /// </summary>
    public bool WritesRow => SurfaceAdvisories || HasStandingFinding || HasSunset || HasDeprecation;

    /// <summary>Whether the provider's announced shutdown is a finding on this version.</summary>
    public bool HasSunset { get; }

    /// <summary>
    /// The registry's deprecation note on this version, or empty. It does not pierce a freeze, because the
    /// version still installs.
    /// </summary>
    public string Deprecation { get; }

    public bool HasDeprecation => Deprecation.Length > 0;

    public bool IsSuppressed => Disposition == ReportDisposition.Suppress;

    /// <summary>
    /// Whether this run may retire an advisory finding: its check completed and no update report already
    /// accounts for it. Unavailable is never clean.
    /// </summary>
    public bool AdvisoryFindingMayRetire { get; }

    /// <summary>Whether the advisory check could not run, so an empty advisory list means nothing.</summary>
    public bool NotVulnChecked { get; }

    /// <summary>How the version counts in the scan summary, given the two facts only the store knows.</summary>
    /// <param name="reportCreated">Whether this run created a report, rather than keeping one that stood.</param>
    /// <param name="suppressionStands">
    /// Whether a suppressed report stands for this version after this run. Read only when suppressed.
    /// </param>
    public ReportWriteResult Result(bool reportCreated, bool suppressionStands)
    {
        if (Disposition == ReportDisposition.Override)
        {
            var standingPiercedUnchecked = NotVulnChecked && !_hasAdvisory;
            return ReportWriteResult.Override(reportCreated, _hasAdvisory, standingPiercedUnchecked);
        }

        if (SurfaceAdvisories)
        {
            return ReportWriteResult.FloatingVulnerable(reportCreated);
        }

        if (IsSuppressed)
        {
            return suppressionStands
                ? ReportWriteResult.Suppress(NotVulnChecked)
                : NotCheckedOrNone();
        }

        return reportCreated
            ? ReportWriteResult.SurfacedUpdate(NotVulnChecked)
            : NotCheckedOrNone();
    }

    /// <summary>
    /// How the version counts when a report the user closed holds its finding back. Only an unavailable
    /// check is left to report.
    /// </summary>
    public ReportWriteResult HeldResult() => NotCheckedOrNone();

    private ReportWriteResult NotCheckedOrNone() =>
        NotVulnChecked ? ReportWriteResult.NotCheckedOnly : ReportWriteResult.None;
}
