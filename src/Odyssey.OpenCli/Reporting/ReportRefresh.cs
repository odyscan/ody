using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// An open update report beside the one a later scan would write for the same upgrade. The later one replaces it only
/// when it gains something and loses nothing, so a source that fails this time never makes a report worse.
/// </summary>
internal sealed record ReportRefresh(ChangeReportContent Open, ChangeReportContent Found)
{
    /// <summary>What the later scan found, with the open report's compare link when it found none.</summary>
    public ChangeReportContent Fresh { get; } = Found.CompareUrl.Length > 0 || Open.CompareUrl.Length == 0
        ? Found
        : Found with { CompareUrl = Open.CompareUrl, HasUnreadCompareLink = false };

    /// <summary>
    /// Whether a scan that found <paramref name="versions"/> is worth building the report for, before anything more is
    /// looked up.
    /// </summary>
    public static bool MayImprove(
        ChangeReportContent open, IReadOnlyList<ChangeReportContent.IntermediateVersion> versions) =>
        (open.HasUnreadNotes || open.HasUnreadCompareLink || !open.HasReadPublicApi || open.UnreadNotesPages is null
            || GainsNotes(open, versions) || ListsNewVersion(open, versions))
        && !LosesNotes(open, versions);

    public bool Improves => Gains && !Loses;

    /// <summary>
    /// Whether a reader finds something newly read, rather than only another version listed or the unread mark
    /// cleared.
    /// </summary>
    public bool SaysSomethingNew =>
        GainsNotes(Open, Fresh.IntermediateVersions)
        || HasFindingMissingFrom(Fresh, Open)
        || HasFindingMissingFrom(Open, Fresh)
        || Fresh.Report.Metadata.Deprecations.Except(Open.Report.Metadata.Deprecations, StringComparer.Ordinal).Any()
        || Fresh.Report.Severity != Open.Report.Severity;

    private bool Gains =>
        GainsNotes(Open, Fresh.IntermediateVersions)
        || ListsNewVersion(Open, Fresh.IntermediateVersions)
        || HasFindingMissingFrom(Fresh, Open)
        || (Open.CompareUrl.Length == 0 && Fresh.CompareUrl.Length > 0)
        || (Open.HasUnreadCompareLink && !Fresh.HasUnreadCompareLink)
        || (!Open.HasReadPublicApi && Fresh.HasReadPublicApi)
        || (Open.UnreadNotesPages is null && Fresh.UnreadNotesPages is not null)
        || (Open.HasUnreadNotes && !Fresh.HasUnreadNotes);

    /// <summary>A finding may go only when everything was read, since then it is no longer there to find.</summary>
    private bool Loses =>
        LosesNotes(Open, Fresh.IntermediateVersions)
        || (Open.HasReadPublicApi && !Fresh.HasReadPublicApi)
        || (Fresh.HasUnreadNotes && HasFindingMissingFrom(Open, Fresh));

    /// <summary>Whether <paramref name="content"/> has a breaking change, removed name or guide that <paramref name="other"/> lacks.</summary>
    private static bool HasFindingMissingFrom(ChangeReportContent content, ChangeReportContent other) =>
        RemovedNames(content).Except(RemovedNames(other)).Any()
        || content.Report.Metadata.BreakingChanges
            .Except(other.Report.Metadata.BreakingChanges, StringComparer.Ordinal)
            .Any()
        || content.MigrationGuides.Except(other.MigrationGuides).Any();

    private static IEnumerable<(string Type, string Member)> RemovedNames(ChangeReportContent content) =>
        content.Report.Metadata.RemovedApis.SelectMany(type => type.Members.DefaultIfEmpty(string.Empty), (type, member) => (type.Type, member));

    private static bool ListsNewVersion(
        ChangeReportContent open, IReadOnlyList<ChangeReportContent.IntermediateVersion> versions) =>
        versions.ExceptBy(open.IntermediateVersions.Select(v => v.VersionString), v => v.VersionString).Any();

    private static bool GainsNotes(
        ChangeReportContent open, IReadOnlyList<ChangeReportContent.IntermediateVersion> versions) =>
        HasBetterNotes(versions, open.IntermediateVersions);

    private static bool LosesNotes(
        ChangeReportContent open, IReadOnlyList<ChangeReportContent.IntermediateVersion> versions) =>
        HasBetterNotes(open.IntermediateVersions, versions);

    /// <summary>
    /// Whether any of <paramref name="versions"/> has better notes than the same version in <paramref name="others"/>,
    /// or has notes when that one is not listed.
    /// </summary>
    private static bool HasBetterNotes(
        IReadOnlyList<ChangeReportContent.IntermediateVersion> versions,
        IReadOnlyList<ChangeReportContent.IntermediateVersion> others)
    {
        var byVersion = others.ToDictionary(v => v.VersionString, StringComparer.Ordinal);
        return versions.Any(v => IsBetter(v, byVersion.GetValueOrDefault(v.VersionString)));
    }

    /// <summary>Notes beat none, and a higher kind beats a lower one when both kinds are known.</summary>
    private static bool IsBetter(
        ChangeReportContent.IntermediateVersion version, ChangeReportContent.IntermediateVersion? than) =>
        version.HasNotes && (than is null || !than.HasNotes || version.NotesKind > than.NotesKind);
}
