using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.OpenCli.Reporting;

/// <summary>What ody could not find for an upgrade, and the links it came across where a reader may find it.</summary>
/// <param name="VersionsWithoutNotes">Lowest first.</param>
/// <param name="MajorsWithoutGuide">The majors crossed with no migration guide found, which may not exist. Lowest first.</param>
/// <param name="CandidateUrls">The pages the registry names for the notes, then the changelog and releases, then the homepage.</param>
internal sealed record UnresolvedUpgrade(
    IReadOnlyList<string> VersionsWithoutNotes, IReadOnlyList<int> MajorsWithoutGuide, IReadOnlyList<string> CandidateUrls)
{
    /// <summary>Endings that only a local network or the machine itself gives a name.</summary>
    private static readonly string[] LocalEndings = [".localhost", ".local", ".internal", ".lan", ".home.arpa"];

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

        IEnumerable<string> urls = [.. content.UnreadNotesPages ?? [], .. report.SourceUrls.Select(GitHubUrl.SourcePage), content.Homepage];
        return new UnresolvedUpgrade(
            versions,
            majors,
            [.. urls.Select(Openable).Where(url => url.Length > 0).DistinctBy(url => url.TrimEnd('/'), StringComparer.Ordinal)]);
    }

    /// <summary>
    /// <paramref name="url"/> when an agent may be told to open it, or empty. Package authors choose these links, so one
    /// to an IP address or a local name, which would reach the reader's own network, is dropped.
    /// </summary>
    public static string Openable(string url) =>
        VersionEnrichment.Linkable(url) is { Length: > 0 } link
        && new Uri(link) is { HostNameType: UriHostNameType.Dns } uri
        && IsPublicName(uri.Host.TrimEnd('.'))
            ? link
            : string.Empty;

    /// <summary>No top-level domain starts with a digit, but the last part of an IP address does, as in <c>127.0.0.1.</c></summary>
    private static bool IsPublicName(string host) =>
        host.LastIndexOf('.') is > 0 and var dot
        && char.IsAsciiLetter(host[dot + 1])
        && !LocalEndings.Any(ending => host.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
}
