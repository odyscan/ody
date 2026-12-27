using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The notes of the prereleases that led to the versions whose own notes list no breaking change. Maintainers often
/// list a major's breaking changes only there.
/// </summary>
internal sealed class PrereleaseNotesLookup(IPrereleaseNotesReader reader)
{
    /// <summary>
    /// The notes for <paramref name="request"/>, from the prereleases that <paramref name="context"/>'s scan found. None
    /// for a workspace that runs a prerelease: its report already has them.
    /// </summary>
    public async Task<PrereleaseNotesAnswer> ForAsync(ReportRequest request, ReportWriteContext context, CancellationToken ct)
    {
        if (VersionNormalizer.IsPrerelease(request.FromVersion))
        {
            return PrereleaseNotesAnswer.None;
        }

        var found = context.VersionDeltas.Concat(context.RecordedDeltas)
            .Where(d => VersionNormalizer.IsPrerelease(d.VersionString))
            .ToDictionary(d => d.VersionString, StringComparer.Ordinal);
        var toRead = PrereleaseSelection.ByStableVersion(request, found.Keys);
        if (toRead.Count == 0)
        {
            return PrereleaseNotesAnswer.None;
        }

        if (!context.CheckAdvisories)
        {
            return PrereleaseNotesAnswer.NotLookedUp;
        }

        var read = await reader
            .ReadAsync(context.Sources, [.. toRead.Values.Select(line => line.Select(v => found[v]).ToList())], ct)
            .ConfigureAwait(false);
        return Answer(toRead, read);
    }

    private static PrereleaseNotesAnswer Answer(
        IReadOnlyDictionary<string, IReadOnlyList<string>> prereleasesByStable, IReadOnlyList<VersionDelta> read)
    {
        var notes = read.ToDictionary(d => d.VersionString, NotesOf, StringComparer.Ordinal);
        return new PrereleaseNotesAnswer(
            prereleasesByStable.ToDictionary(
                line => line.Key,
                IReadOnlyList<PrereleaseNotes> (line) =>
                    [.. line.Value.Where(notes.ContainsKey).Select(p => new PrereleaseNotes(p, notes[p]))],
                StringComparer.Ordinal),
            CouldNotLook: read.Any(d => d.HasUnansweredSource && notes[d.VersionString].Count == 0));
    }

    private static IReadOnlyList<string> NotesOf(VersionDelta prerelease) =>
        [.. prerelease.Enrichments.OwnNotes().Select(n => n.Text)];
}
