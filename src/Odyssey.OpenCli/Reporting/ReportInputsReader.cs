using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Reporting;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Reads what both report paths grade an integration by, in the order they have always read it.</summary>
internal sealed class ReportInputsReader(
    ILocalStore localStore,
    TransitivePackageStore otherVersions,
    ChangeReportStore reports,
    IntegrationVersionStore versions,
    IntegrationAdvisoryCheck advisories,
    IEnumerable<IVersionMetadataComparer> metadataComparers)
{
    private readonly IReadOnlyDictionary<string, IVersionMetadataComparer> _metadataComparers =
        metadataComparers.ByEcosystem();

    /// <summary>
    /// The integration's inputs, or null when no integration has <paramref name="integrationId"/>. Advisories are
    /// checked on <paramref name="version"/>; <paramref name="checkAdvisories"/> is false for an offline run.
    /// </summary>
    public async Task<ReportInputs?> ReadAsync(
        Guid integrationId, string version, bool checkAdvisories, CancellationToken ct)
    {
        var entry = await localStore.FindIntegrationByIdAsync(integrationId, ct).ConfigureAwait(false);
        if (entry is null)
        {
            return null;
        }

        var occurrences = await localStore.ListOccurrencesAsync(integrationId, ct).ConfigureAwait(false);
        var (found, unavailable) = await advisories.CheckAsync(entry, version, checkAdvisories, ct).ConfigureAwait(false);
        var others = await otherVersions.ListAsync(entry.Ecosystem, entry.Identifier, ct).ConfigureAwait(false);
        var existing = await reports.ListAsync(entry.Id, ct).ConfigureAwait(false);

        return new ReportInputs(
            entry,
            DistinctManifestPaths(occurrences),
            occurrences.Select(o => o.IsFrozen).ToFrozenState(),
            found,
            unavailable,
            existing)
        {
            CurrentVersionPaths = DistinctManifestPaths(occurrences.Where(o => !IsAnotherVersion(o, others))),
        };
    }

    /// <summary>
    /// The stored metadata of <paramref name="version"/>, and its deprecation note or empty. When
    /// <paramref name="canBeStored"/> is false (no row can hold the version, such as a blank one), it is not read
    /// and the metadata is null.
    /// </summary>
    public async Task<(JsonObject? Metadata, string Deprecation)> ReadVersionAsync(
        InventoryEntry entry, string version, bool canBeStored, CancellationToken ct)
    {
        var metadata = canBeStored
            ? await versions.GetMetadataIgnoringCaseAsync(entry.Id, version, ct).ConfigureAwait(false)
            : null;
        return (metadata, DeprecationOf(entry, version, metadata));
    }

    private string DeprecationOf(InventoryEntry entry, string version, JsonObject? metadata) =>
        _metadataComparers.TryGetValue(entry.Ecosystem, out var comparer)
            ? comparer.DeprecationNote(new VersionMetadata(version, metadata)) ?? string.Empty
            : string.Empty;

    private static bool IsAnotherVersion(OccurrenceRecord occurrence, IReadOnlyList<TransitivePackageRecord> others) =>
        others.Any(other =>
            string.Equals(other.Version, occurrence.ResolvedVersion, StringComparison.OrdinalIgnoreCase)
            && other.Files.Contains(occurrence.ManifestPath, StringComparer.Ordinal));

    private static List<string> DistinctManifestPaths(IEnumerable<OccurrenceRecord> occurrences) =>
        occurrences
            .Select(o => o.ManifestPath)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
}
