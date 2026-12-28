using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Where the scan pipeline reads and writes an integration's versions, transitions and source state.</summary>
public interface IScanStore
{
    /// <summary>Loads the integration to scan, with its sources and resolved floor, or <c>null</c> when not found.</summary>
    /// <remarks>
    /// May write as well as read: a store that caches the floor records it here, since every scan starts
    /// here and no early return can skip it.
    /// </remarks>
    Task<ScanTarget?> LoadScanTargetAsync(Guid integrationId, CancellationToken ct);

    /// <summary>
    /// The id of the given version, creating a placeholder when none exists. A <c>null</c> or empty version
    /// gets a stable sentinel id, so the first transition still has a "from" version.
    /// </summary>
    Task<Guid> GetOrCreateVersionIdAsync(
        Guid integrationId, string? version, CancellationToken ct);

    /// <summary>The given versions this integration holds, keyed by version string.</summary>
    Task<IReadOnlyDictionary<string, IntegrationVersion>> GetExistingVersionsAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken ct);

    /// <summary>The id and stored metadata bag of each given version this integration holds, by version string.</summary>
    /// <remarks>
    /// A cheap <see cref="GetExistingVersionsAsync"/> without release notes, since every scan asks about
    /// every listed version. Callers batch <paramref name="versionStrings"/>, so a long list stays under
    /// SQLite's bound-parameter limit.
    /// </remarks>
    Task<IReadOnlyDictionary<string, StoredVersionMetadata>> GetVersionMetadataAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken ct);

    /// <summary>
    /// Up to <paramref name="limit"/> held versions, prereleases only with <paramref name="includePrerelease"/>,
    /// whose notes are empty or below <paramref name="kindBelow"/>, stored after <paramref name="storedSince"/>.
    /// Older ones are returned too, once, when sources were found after they were stored; they come last.
    /// Within each group, never-claimed rows first, then the least recently claimed, oldest first. Each is stamped as claimed.
    /// </summary>
    Task<IReadOnlyDictionary<string, NotesAwaitingRetry>> ClaimVersionsAwaitingNotesAsync(
        Guid integrationId, DateTime storedSince, EnrichmentKind kindBelow, bool includePrerelease, int limit,
        CancellationToken ct);

    /// <summary>Every version string this integration holds, including ones already standing <c>removed</c>.</summary>
    /// <remarks>
    /// Only versions a registry named: a placeholder row the store made itself is left out, or the scan
    /// would report it removed.
    /// </remarks>
    Task<IReadOnlyList<string>> GetVersionStringsAsync(Guid integrationId, CancellationToken ct);

    /// <summary>The stored transitions whose <c>ToVersionId</c> is in the given set.</summary>
    Task<IReadOnlyList<VersionTransition>> GetExistingTransitionsAsync(
        Guid integrationId, IReadOnlySet<Guid> toVersionIds, CancellationToken ct);

    Task<IntegrationVersion?> GetVersionByIdAsync(Guid versionId, CancellationToken ct);

    /// <summary>Saves the versions, which a store may upsert, and the new transitions in one unit of work.</summary>
    /// <remarks>A store that caches the floor advances it here, with the rows, so the two never disagree.</remarks>
    /// <exception cref="ScanStorageConflictException">
    /// A concurrent scan of the same integration won the race to write. Nothing was committed.
    /// </exception>
    Task PersistVersionsAndTransitionsAsync(
        Guid integrationId,
        IReadOnlyList<IntegrationVersion> versions,
        IReadOnlyList<VersionTransition> newTransitions,
        CancellationToken ct);

    /// <summary>
    /// Merges each restatement's partial bag into its version row, and fills its notes when the restatement
    /// carries better ones. Its own unit of work, after <see cref="PersistVersionsAndTransitionsAsync"/>; never
    /// moves the floor. May throw: a failure costs only the restatement, which the next scan repeats.
    /// </summary>
    /// <remarks>Merged at write time, since the bag may have other writers; a restatement that changes nothing writes nothing.</remarks>
    Task ApplyRestatementsAsync(
        Guid integrationId,
        IReadOnlyList<VersionRestatement> restatements,
        CancellationToken ct);

    Task PersistSourceStatesAsync(IReadOnlyList<ScanSourceState> sources, CancellationToken ct);

    /// <summary>
    /// Saves the sources the pre-scan steps rewrote and added. An added source shares the credential of
    /// <see cref="ScanSourceState.DerivedFromSourceId"/>.
    /// </summary>
    /// <remarks>One save, because a rewritten source is not probed again: saved without the sources found with it,
    /// those are lost for good.</remarks>
    Task PersistProbedSourcesAsync(
        IReadOnlyList<ScanSourceState> rewritten, IReadOnlyList<ScanSourceState> added, CancellationToken ct);
}
