using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// A stored version of an integration, as the scan pipeline reads and writes it through an
/// <see cref="IScanStore"/>. <paramref name="ReleasedAt"/> is <c>null</c> when the registry gave no date.
/// <paramref name="ReleaseNotes"/> is empty and <paramref name="Metadata"/>, a JSON object, is <c>null</c> when
/// there are none.
/// </summary>
public sealed record IntegrationVersion(
    Guid Id,
    string Version,
    DateTime? ReleasedAt,
    string ReleaseNotes,
    string? Metadata
)
{
    /// <summary>What <see cref="ReleaseNotes"/> came from, so a later scan can tell whether a candidate beats it.</summary>
    public EnrichmentKind ReleaseNotesKind { get; init; }

    /// <summary>Where <see cref="ReleaseNotes"/> can be read in full; empty when unknown.</summary>
    public string ReleaseNotesUrl { get; init; } = string.Empty;

    /// <summary>
    /// <see cref="VersionDelta.UnreadNotesPage"/>, set when the row is created without notes; a store drops it once notes
    /// arrive. Unchecked, so it goes through <see cref="CandidateLinks"/> before anyone sees it.
    /// </summary>
    public string UnreadNotesPage { get; init; } = string.Empty;

    /// <summary>
    /// The package's homepage as the registry states it for this version; empty when it names none. Unchecked, so it
    /// goes through <see cref="CandidateLinks"/> before anyone sees it.
    /// </summary>
    public string Homepage { get; init; } = string.Empty;

    /// <summary>
    /// A new row for a delta, its stored notes narrowed to one enrichment; every enrichment still reaches the
    /// report writer. The id is made here, not by the store: the transition needs it before anything is saved,
    /// and the SQLite store has no default to fall back on.
    /// </summary>
    internal static IntegrationVersion For(VersionDelta delta)
    {
        var notes = delta.Enrichments.StoredNotes();
        return new IntegrationVersion(
            Guid.CreateVersion7(),
            delta.VersionString,
            delta.ReleaseDate == DateTime.MinValue ? null : delta.ReleaseDate,
            notes?.Text ?? string.Empty,
            delta.Metadata?.ToString())
        {
            ReleaseNotesKind = notes?.Kind ?? EnrichmentKind.Unspecified,
            ReleaseNotesUrl = notes?.Url ?? string.Empty,
            UnreadNotesPage = notes is null ? delta.UnreadNotesPage : string.Empty,
            Homepage = delta.Homepage,
        };
    }

    /// <summary>A new row, with no notes, for a candidate the store does not hold.</summary>
    internal static IntegrationVersion Unheld(VersionInfo candidate) =>
        new(Guid.CreateVersion7(), candidate.Version, candidate.ReleasedAt, string.Empty, candidate.Metadata);
}
