using System.Collections.Concurrent;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// What each enrichment source's enricher reported in one scan, keyed by
/// <see cref="ConfiguredSource.SourceId"/>: null when it answered, the failure when it did not.
/// </summary>
/// <remarks>Enrichers run in parallel, so writes may come from several threads.</remarks>
internal sealed class EnrichmentOutcomes
{
    private readonly ConcurrentDictionary<Guid, Exception?> _outcomes = new();

    /// <summary>
    /// Records that the source answered, with notes or without. That settles it as up for the whole scan:
    /// one version it answered for outweighs any it failed on.
    /// </summary>
    public void Answered(ConfiguredSource source)
    {
        if (source.SourceId.HasValue)
            _outcomes[source.SourceId.Value] = null;
    }

    /// <summary>
    /// Records a failure, unless the source already answered this scan. Never a plain overwrite like
    /// <see cref="Answered"/>: versions fail and answer in any order, and the answer has to win.
    /// </summary>
    public void Failed(ConfiguredSource source, Exception failure)
    {
        if (source.SourceId.HasValue)
            _outcomes.AddOrUpdate(source.SourceId.Value, failure, (_, previous) => previous is null ? null : failure);
    }

    /// <summary>
    /// These outcomes with the detectors' laid over them. A source that is both polled and enriched, such
    /// as a NuGet feed, is judged by its detector: that it answered is what says the source is up.
    /// </summary>
    public Dictionary<Guid, Exception?> MergedWith(IReadOnlyDictionary<Guid, Exception?> detectorOutcomes)
    {
        var merged = new Dictionary<Guid, Exception?>(_outcomes);
        foreach (var (sourceId, outcome) in detectorOutcomes)
            merged[sourceId] = outcome;
        return merged;
    }
}
