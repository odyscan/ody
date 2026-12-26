using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.OpenCli.Reporting;

/// <summary>What ody could not find for an upgrade, and the links it came across where a reader may find it.</summary>
/// <param name="VersionsWithoutNotes">Lowest first.</param>
/// <param name="MajorsWithoutGuide">The majors crossed with no migration guide found, which may not exist. Lowest first.</param>
/// <param name="CandidateUrls">The pages the registry names for the notes, then the changelog and releases, then the homepage.</param>
internal sealed record UnresolvedUpgrade(
    IReadOnlyList<string> VersionsWithoutNotes, IReadOnlyList<int> MajorsWithoutGuide, IReadOnlyList<string> CandidateUrls)
{
    /// <summary>What <paramref name="report"/> leaves open, or null when nothing is missing.</summary>
    public static UnresolvedUpgrade? Of(ChangeReportRecord report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var content = report.Content;
        string[] versions =
        [
            .. content.IntermediateVersions
                .Where(v => !v.HasNotes)
                .Select(v => v.VersionString),
        ];
        var majors = MigrationGuideSearch.MajorsWithoutGuide(report.FromVersion, report.ToVersion, content.MigrationGuides);
        if (versions.Length == 0 && majors.Count == 0)
        {
            return null;
        }

        return new UnresolvedUpgrade(
            versions,
            majors,
            CandidateLinks.Of(content.UnreadNotesPages ?? [], report.SourceUrls, content.Homepage));
    }
}
