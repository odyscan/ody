using Odyssey.Abstractions.Scanner;
using System.Text.Json.Nodes;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// The registry's current facts about a version the store already holds: the scan's second output beside its
/// <see cref="VersionDelta"/>s. <c>Metadata</c> is a partial bag, not a merged row: only keys present are
/// written, since a missing key may belong to another writer, and a key set to null clears.
/// </summary>
/// <remarks>The store merges at write time: the bag may have other writers, so one merged earlier could be stale.</remarks>
public sealed record VersionRestatement(
    Guid VersionId,
    JsonObject Metadata
)
{
    /// <summary>
    /// Better notes for a row whose stored notes are empty or weak, or empty for none. A store writes them
    /// only onto a row whose notes are still empty or of a lower <see cref="ReleaseNotesKind"/>, so a
    /// concurrent writer's better notes are never replaced.
    /// </summary>
    public string ReleaseNotes { get; init; } = string.Empty;

    /// <summary>The kind of <see cref="ReleaseNotes"/>, stored with them.</summary>
    public EnrichmentKind ReleaseNotesKind { get; init; }

    /// <summary>The link of <see cref="ReleaseNotes"/>, stored with them; empty when unknown.</summary>
    public string ReleaseNotesUrl { get; init; } = string.Empty;
}
