using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>The links where a reader may find the release notes or migration guide a report lacks.</summary>
public static class CandidateLinks
{
    private const int MaxNotesPages = 3;

    /// <summary>Endings that only a local network or the machine itself gives a name.</summary>
    private static readonly string[] LocalEndings = [".localhost", ".local", ".internal", ".lan", ".home.arpa"];

    /// <summary>The openable links, each page once: the notes pages, then the changelog and releases, then the homepage.</summary>
    public static IReadOnlyList<string> Of(IEnumerable<string> notesPages, IEnumerable<string> sourceUrls, string homepage)
    {
        IEnumerable<string> urls = [.. notesPages, .. sourceUrls.Select(GitHubUrl.SourcePage), homepage];
        return [.. urls.Select(Openable).Where(url => url.Length > 0).DistinctBy(url => url.TrimEnd('/'), StringComparer.Ordinal)];
    }

    /// <summary>
    /// The first few openable pages of <paramref name="newestFirst"/>, since a package that gives each version its own
    /// page would fill the report with them.
    /// </summary>
    public static IReadOnlyList<string> NotesPages(IEnumerable<string> newestFirst) =>
        [.. newestFirst.Select(Openable).Where(page => page.Length > 0).Distinct(StringComparer.Ordinal).Take(MaxNotesPages)];

    /// <summary>
    /// <paramref name="url"/> when a reader or an agent may be told to open it, or empty. Package authors choose these
    /// links, so one to an IP address or a local name, which would reach the reader's own network, is dropped.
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
