using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What one source gave a version: its notes, or the ending that explains why not.</summary>
/// <param name="Source">The enrichment source asked.</param>
/// <param name="Enrichment">Its notes, or null when it gave none.</param>
/// <param name="Ending">Why the source gave no notes; null when it answered with notes.</param>
internal sealed record SourceAnswer(ConfiguredSource Source, VersionEnrichment? Enrichment, EnrichmentEnding? Ending)
{
    private const string NoSourceConfigured = "no source configured";

    /// <summary>Whether the source failed or was parked, so it may have notes nobody read.</summary>
    public bool WentUnanswered => Ending?.CountsAgainstParking == true;

    public static SourceAnswer WithNotes(ConfiguredSource source, VersionEnrichment notes) => new(source, notes, null);

    public static SourceAnswer Ended(ConfiguredSource source, EnrichmentEnding ending) => new(source, null, ending);

    /// <summary>
    /// Why a version with no notes has none, per source, from what each source gave it. A source that is for other
    /// versions is named only when no source is for this one.
    /// </summary>
    public static string NoNotesReason(IReadOnlyList<SourceAnswer> answers)
    {
        if (answers.Count == 0)
            return NoSourceConfigured;

        var asked = answers.Where(a => !a.IsForOtherVersions).ToList();
        return string.Join("; ", (asked.Count > 0 ? asked : answers).Select(a => $"{a.Source.Type.Word}: {a.Ending?.ReportText}"));
    }

    private bool IsForOtherVersions => Ending == EnrichmentEnding.BeforeFirstVersion || Ending == EnrichmentEnding.AfterLastVersion;
}
