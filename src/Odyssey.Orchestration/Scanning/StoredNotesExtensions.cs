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

        /// <summary>The ranked notes written for this version. Registry text is left out: it can cover every version.</summary>
        public IReadOnlyList<VersionEnrichment> OwnNotes() =>
            [.. enrichments.RankedNotes().Where(e => e.Kind > EnrichmentKind.RegistryMetadata)];

        /// <summary>The one enrichment a version keeps, chosen by kind rather than by where it landed in source order.</summary>
        public VersionEnrichment? StoredNotes() => enrichments.RankedNotes().FirstOrDefault();
    }
}
