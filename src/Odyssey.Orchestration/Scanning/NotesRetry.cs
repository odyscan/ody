using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Which notes a scan found for stored versions that were waiting for better ones, and how they join the
/// restatements.
/// </summary>
internal static class NotesRetry
{
    /// <summary>The notes this scan found that beat what stored versions hold, keyed by row.</summary>
    /// <param name="awaitingNotes">The stored versions waiting for notes, by version string.</param>
    /// <param name="recoveredEnrichments">What the scan found for them, by version string.</param>
    /// <returns>The notes by row, and the versions recovered (had none) and upgraded (had weak ones).</returns>
    public static (IReadOnlyDictionary<Guid, VersionEnrichment> NotesToFill, IReadOnlyList<string> Recovered, IReadOnlyList<string> Upgraded) Find(
        IReadOnlyDictionary<string, NotesAwaitingRetry> awaitingNotes,
        IReadOnlyDictionary<string, IReadOnlyList<VersionEnrichment>> recoveredEnrichments)
    {
        var notesToFill = new Dictionary<Guid, VersionEnrichment>();
        var recovered = new List<string>();
        var upgraded = new List<string>();
        foreach (var (version, enrichments) in recoveredEnrichments)
        {
            if (!awaitingNotes.TryGetValue(version, out var stored))
                continue;

            var notes = enrichments.StoredNotes();
            if (notes is null || !stored.IsImprovedBy(notes))
                continue;

            (stored.Kind is null ? recovered : upgraded).Add(version);
            notesToFill[stored.VersionId] = notes;
        }

        return (notesToFill, recovered, upgraded);
    }

    /// <summary>
    /// Folds recovered notes into the restatements, one per row: the stores key a restatement by row, and
    /// a version can be both restated and recovered in one scan.
    /// </summary>
    public static IReadOnlyList<VersionRestatement> FoldInto(
        IReadOnlyList<VersionRestatement> restatements, IReadOnlyDictionary<Guid, VersionEnrichment> notesToFill)
    {
        if (notesToFill.Count == 0)
            return restatements;

        var unclaimed = new Dictionary<Guid, VersionEnrichment>(notesToFill);
        var merged = new List<VersionRestatement>(restatements.Count + unclaimed.Count);
        foreach (var restatement in restatements)
        {
            merged.Add(unclaimed.Remove(restatement.VersionId, out var notes)
                ? restatement with
                {
                    ReleaseNotes = notes.Text,
                    ReleaseNotesKind = notes.Kind,
                    ReleaseNotesUrl = notes.Url,
                }
                : restatement);
        }

        merged.AddRange(unclaimed.Select(n =>
            new VersionRestatement(n.Key, [])
            {
                ReleaseNotes = n.Value.Text,
                ReleaseNotesKind = n.Value.Kind,
                ReleaseNotesUrl = n.Value.Url,
            }));
        return merged;
    }
}
