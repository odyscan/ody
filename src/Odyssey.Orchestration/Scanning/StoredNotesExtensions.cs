using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Which of a version's enrichments becomes its stored release notes.</summary>
public static class StoredNotesExtensions
{
    extension(IEnumerable<VersionEnrichment> enrichments)
    {
        /// <summary>The enrichments with text, best kind first; ties keep source order.</summary>
        /// <remarks>Blank text is dropped before ranking, or a blank winner would beat a lower kind with real text.</remarks>
        public IReadOnlyList<VersionEnrichment> RankedNotes() =>
            [.. enrichments.Where(e => !string.IsNullOrWhiteSpace(e.Text)).OrderByDescending(e => e.Kind)];

        /// <summary>The one enrichment a version keeps, chosen by kind rather than by where it landed in source order.</summary>
        public VersionEnrichment? StoredNotes() => enrichments.RankedNotes().FirstOrDefault();

        /// <summary>
        /// The link of the <see cref="StoredNotes"/>, so a report links the notes the version keeps; empty for none.
        /// </summary>
        public string StoredNotesUrl() => enrichments.StoredNotes()?.Url ?? string.Empty;
    }
}
