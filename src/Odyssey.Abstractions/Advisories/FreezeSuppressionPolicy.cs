using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// Decides how a change report is placed (surface, suppress, or pierce a freeze) and whether advisories
/// show on it. Pure, so every report writer reaches the same verdict.
/// </summary>
public static class FreezeSuppressionPolicy
{
    public static CurrentVersionVerdict GradeCurrentVersion(CurrentVersionFacts facts) => new(facts);

    /// <summary>
    /// Grades an update report written against the version an integration is moving off.
    /// <paramref name="hasStatedAdvisory"/> says whether the update report this one replaces states an advisory,
    /// which an unavailable lookup carries.
    /// </summary>
    public static UpdateVerdict GradeUpdate(
        FrozenState frozenState, bool hasAdvisory, bool advisoryUnavailable, bool hasStatedAdvisory = false) =>
        new(GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = frozenState,
            HasAdvisory = hasAdvisory,
            AdvisoryUnavailable = advisoryUnavailable,
            HasStatedAdvisory = hasStatedAdvisory,
        }));

    /// <summary>
    /// Decides where an integration's report goes. <paramref name="piercesFreeze"/> says the frozen version has a
    /// defect a freeze cannot hide, such as an advisory or removal. Only a fully frozen integration is suppressed, and
    /// change severity never pierces a freeze, since a freeze says the update is not wanted.
    /// </summary>
    internal static ReportDisposition Evaluate(FrozenState frozenState, bool piercesFreeze)
    {
        if (frozenState != FrozenState.Frozen)
        {
            return ReportDisposition.Surface;
        }

        return piercesFreeze ? ReportDisposition.Override : ReportDisposition.Suppress;
    }

    internal static bool ShouldSurfaceAdvisories(ReportDisposition disposition, bool hasAdvisory)
        => disposition != ReportDisposition.Suppress && hasAdvisory;

    internal static bool StandingPiercesFreeze(RegistryStanding? standing) => standing == RegistryStanding.Removed;
}
