using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// Adds prerelease notes to a report request, for the versions whose own notes list no breaking change. Maintainers
/// often list a major's breaking changes only in the notes of its prereleases.
/// </summary>
internal sealed class PrereleaseNotesLookup(IPrereleaseNotesReader reader)
{
    /// <summary>
    /// <paramref name="request"/> with the notes of the prereleases that <paramref name="context"/>'s scan found. A
    /// workspace that runs a prerelease already has them in its report.
    /// </summary>
    public async Task<ReportRequest> AddToAsync(ReportRequest request, ReportWriteContext context, CancellationToken ct)
    {
        if (VersionNormalizer.IsPrerelease(request.FromVersion))
        {
            return request;
        }

        var found = context.VersionDeltas.Concat(context.RecordedDeltas)
            .Where(d => VersionNormalizer.IsPrerelease(d.VersionString))
            .ToDictionary(d => d.VersionString, StringComparer.Ordinal);
        var toRead = PrereleaseSelection.ByStableVersion(request, found.Keys);
        if (toRead.Count == 0)
        {
            return request;
        }

        if (!context.CheckAdvisories)
        {
            return request with { HasUnreadPrereleaseNotes = true };
        }

        var read = await reader
            .ReadAsync(context.Sources, [.. toRead.Values.Select(line => line.Select(v => found[v]).ToList())], ct)
            .ConfigureAwait(false);
        return WithNotes(request, toRead, read);
    }

    private static ReportRequest WithNotes(
        ReportRequest request,
        IReadOnlyDictionary<string, IReadOnlyList<string>> prereleasesByStable,
        IReadOnlyList<VersionDelta> read)
    {
        var notes = read.ToDictionary(d => d.VersionString, NotesOf, StringComparer.Ordinal);
        return request with
        {
            HasUnreadPrereleaseNotes = read.Any(d => d.HasUnansweredSource && notes[d.VersionString].Count == 0),
            VersionChangelogs =
            [
                .. request.VersionChangelogs.Select(c => prereleasesByStable.TryGetValue(c.VersionString, out var prereleases)
                    ? c with { Prereleases = [.. prereleases.Where(notes.ContainsKey).Select(p => new PrereleaseNotes(p, notes[p]))] }
                    : c),
            ],
        };
    }

    private static IReadOnlyList<string> NotesOf(VersionDelta prerelease) =>
        [.. prerelease.Enrichments.OwnNotes().Select(n => n.Text)];
}
