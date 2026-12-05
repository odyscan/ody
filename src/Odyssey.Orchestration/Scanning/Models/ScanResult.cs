using System.Collections.ObjectModel;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// What a scan found. <c>Versions</c> are new, above the floor; <c>RestatementCandidates</c> are older ones the same
/// fetch returned, which the pipeline restates where it holds them. <c>Enumerated</c> means every detector returned
/// its public registry's complete list, so a version not named is no longer offered. <c>SourceOutcomes</c> holds,
/// by source id, the failure or null of each source asked (the detector's, if asked by both); health is charged from it.
/// </summary>
public sealed record ScanResult(
    IReadOnlyList<VersionDelta> Versions,
    IReadOnlyList<VersionInfo> RestatementCandidates,
    bool Enumerated,
    IReadOnlyDictionary<Guid, Exception?> SourceOutcomes
)
{
    /// <summary>
    /// Candidates the store does not hold, above the lowest version it does: releases onto an older line
    /// after a newer one. Enriched like <see cref="Versions"/>, oldest first, each directed to transition
    /// from the version just below it. Kept apart because they sit below the floor.
    /// </summary>
    internal IReadOnlyList<VersionDelta> Backports { get; init; } = [];

    /// <summary>Enrichment sources this scan stopped asking, for the scan summary.</summary>
    public IReadOnlyList<ParkedSource> Parked { get; init; } = [];

    /// <summary>
    /// What the enrichers gave each <see cref="ScanRequest.VersionsAwaitingNotes"/> entry that at least one
    /// source answered.
    /// </summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<VersionEnrichment>> RecoveredEnrichments { get; init; } =
        ReadOnlyDictionary<string, IReadOnlyList<VersionEnrichment>>.Empty;

    /// <summary>
    /// The <see cref="VersionDetection.DetectorState"/> each source's detector returned, keyed by
    /// <see cref="ConfiguredSource.SourceId"/>, for the sources that returned one.
    /// </summary>
    internal IReadOnlyDictionary<Guid, string> DetectorStates { get; init; } =
        ReadOnlyDictionary<Guid, string>.Empty;

    /// <summary>Whether the scan found no new version above the floor and no backport below it.</summary>
    internal bool FoundNothingNew => Versions.Count == 0 && Backports.Count == 0;

    /// <summary>
    /// Whether a held version the scan did not return may be concluded removed: only when it
    /// <see cref="Enumerated"/> and returned something. Finding nothing at all looks like a missing
    /// package, a rename or an outage, never every version removed at once. Removing a whole package is a
    /// separate concern.
    /// </summary>
    internal bool CanConcludeAbsence => Enumerated && (Versions.Count > 0 || RestatementCandidates.Count > 0);

    /// <summary>Every version the scan returned, new or held.</summary>
    internal IReadOnlySet<string> ObservedVersions(StringComparer versionComparer) =>
        Versions.Select(d => d.VersionString)
            .Concat(RestatementCandidates.Select(c => c.Version))
            .ToHashSet(versionComparer);

    /// <summary>A scan that found nothing and ran no detector.</summary>
    public static ScanResult Empty { get; } =
        new([], [], Enumerated: false, ReadOnlyDictionary<Guid, Exception?>.Empty);
}
