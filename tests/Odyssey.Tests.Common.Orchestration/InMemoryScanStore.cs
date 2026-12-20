using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>Runs the scan pipeline with no database. Not sealed, so a fake overrides only what it needs.</summary>
/// <remarks>
/// Holds one integration: reads ignore the <c>integrationId</c>, so use an instance per integration. The notes claim
/// ignores <c>storedSince</c>, as every row of one process is inside the window, and counts claims in place of a time.
/// </remarks>
public class InMemoryScanStore : IScanStore
{
    /// <summary>The integration returned by <see cref="LoadScanTargetAsync"/>.</summary>
    public ScanTarget? Target { get; set; }

    /// <summary>Seeded and persisted versions.</summary>
    public List<IntegrationVersion> Versions { get; } = [];

    /// <summary>Seeded and persisted transitions.</summary>
    public List<VersionTransition> Transitions { get; } = [];

    private readonly Dictionary<Guid, int> _notesClaimedAt = [];
    private int _notesClaims;

    /// <summary>Source URLs rewritten via <see cref="PersistProbedSourcesAsync"/>.</summary>
    public Dictionary<Guid, string> RewrittenSourceUrls { get; } = [];

    /// <summary>Sources added via <see cref="PersistProbedSourcesAsync"/>.</summary>
    public List<ScanSourceState> AddedSources { get; } = [];

    public bool SourceStatesPersisted { get; private set; }

    /// <summary>Returned by <see cref="GetOrCreateVersionIdAsync"/> for a version not held.</summary>
    public Guid LatestKnownVersionId { get; set; } = Guid.CreateVersion7();

    /// <inheritdoc />
    public virtual Task<ScanTarget?> LoadScanTargetAsync(Guid integrationId, CancellationToken ct) =>
        Task.FromResult(Target);

    /// <inheritdoc />
    public Task<Guid> GetOrCreateVersionIdAsync(
        Guid integrationId, string? version, CancellationToken ct)
    {
        var existing = Versions.FirstOrDefault(v => v.Version == version);
        return Task.FromResult(existing?.Id ?? LatestKnownVersionId);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, IntegrationVersion>> GetExistingVersionsAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken ct)
    {
        var wanted = versionStrings.ToHashSet();
        IReadOnlyDictionary<string, IntegrationVersion> result = Versions
            .Where(v => wanted.Contains(v.Version))
            .GroupBy(v => v.Version)
            .ToDictionary(g => g.Key, g => g.First());
        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, StoredVersionMetadata>> GetVersionMetadataAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken ct)
    {
        var wanted = versionStrings.ToHashSet(StringComparer.Ordinal);
        IReadOnlyDictionary<string, StoredVersionMetadata> result = Versions
            .Where(v => wanted.Contains(v.Version))
            .GroupBy(v => v.Version, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => new StoredVersionMetadata(
                    g.First().Id, g.Key, MetadataBag.TryParse(g.First().Metadata, NullLogger.Instance)),
                StringComparer.Ordinal);
        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, NotesAwaitingRetry>> ClaimVersionsAwaitingNotesAsync(
        Guid integrationId, DateTime storedSince, EnrichmentKind kindBelow, bool includePrerelease, int limit,
        CancellationToken ct)
    {
        _notesClaims++;
        IReadOnlyDictionary<string, NotesAwaitingRetry> result = Versions
            .Where(v => Outranks(kindBelow, v.ReleaseNotes, v.ReleaseNotesKind))
            .Where(v => includePrerelease || !VersionNormalizer.IsPrerelease(v.Version))
            .DistinctBy(v => v.Version, StringComparer.Ordinal)
            .OrderBy(v => _notesClaimedAt.GetValueOrDefault(v.Id))
            .Take(limit)
            .ToDictionary(
                v => v.Version,
                v => new NotesAwaitingRetry(
                    v.Id, string.IsNullOrEmpty(v.ReleaseNotes) ? null : v.ReleaseNotesKind, v.ReleasedAt),
                StringComparer.Ordinal);
        foreach (var awaiting in result.Values)
            _notesClaimedAt[awaiting.VersionId] = _notesClaims;
        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetVersionStringsAsync(Guid integrationId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([.. Versions.Select(v => v.Version).Distinct(StringComparer.Ordinal)]);

    /// <inheritdoc />
    public Task<IReadOnlyList<VersionTransition>> GetExistingTransitionsAsync(
        Guid integrationId, IReadOnlySet<Guid> toVersionIds, CancellationToken ct)
    {
        IReadOnlyList<VersionTransition> result = Transitions
            .Where(t => toVersionIds.Contains(t.ToVersionId))
            .ToList();
        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public Task<IntegrationVersion?> GetVersionByIdAsync(Guid versionId, CancellationToken ct) =>
        Task.FromResult(Versions.FirstOrDefault(v => v.Id == versionId));

    /// <inheritdoc />
    public virtual Task PersistVersionsAndTransitionsAsync(
        Guid integrationId,
        IReadOnlyList<IntegrationVersion> versions,
        IReadOnlyList<VersionTransition> newTransitions,
        CancellationToken ct)
    {
        Versions.AddRange(versions);
        Transitions.AddRange(newTransitions);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public virtual Task ApplyRestatementsAsync(
        Guid integrationId, IReadOnlyList<VersionRestatement> restatements, CancellationToken ct)
    {
        if (restatements.Count == 0)
            return Task.CompletedTask;

        var indexById = new Dictionary<Guid, int>(Versions.Count);
        for (var i = 0; i < Versions.Count; i++)
            indexById[Versions[i].Id] = i;

        foreach (var restatement in restatements)
        {
            if (!indexById.TryGetValue(restatement.VersionId, out var index))
                continue;

            if (MetadataBag.TryMerge(
                    Versions[index].Metadata, restatement.Metadata, NullLogger.Instance, out var merged))
            {
                Versions[index] = Versions[index] with { Metadata = merged };
            }

            if (restatement.ReleaseNotes.Length > 0
                && Outranks(restatement.ReleaseNotesKind, Versions[index].ReleaseNotes, Versions[index].ReleaseNotesKind))
            {
                Versions[index] = Versions[index] with
                {
                    ReleaseNotes = restatement.ReleaseNotes,
                    ReleaseNotesKind = restatement.ReleaseNotesKind,
                };
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task PersistSourceStatesAsync(IReadOnlyList<ScanSourceState> sources, CancellationToken ct)
    {
        SourceStatesPersisted = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task PersistProbedSourcesAsync(
        IReadOnlyList<ScanSourceState> rewritten, IReadOnlyList<ScanSourceState> added, CancellationToken ct)
    {
        foreach (var source in rewritten)
            RewrittenSourceUrls[source.Id] = source.Url;
        AddedSources.AddRange(added);
        return Task.CompletedTask;
    }

    private static bool Outranks(EnrichmentKind kind, string? storedNotes, EnrichmentKind storedKind) =>
        string.IsNullOrEmpty(storedNotes) || storedKind < kind;
}
