using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What one scan's enrichment found.</summary>
/// <param name="Deltas">One per version asked about, in the order asked.</param>
/// <param name="Parked">The sources the scan stopped asking, for the summary.</param>
/// <param name="Recovered">The notes found for versions awaiting them, for those that got any.</param>
/// <param name="Outcomes">What each enrichment source's enricher reported.</param>
internal sealed record EnrichmentResult(
    IReadOnlyList<VersionDelta> Deltas,
    IReadOnlyList<ParkedSource> Parked,
    IReadOnlyDictionary<string, IReadOnlyList<VersionEnrichment>> Recovered,
    EnrichmentOutcomes Outcomes);
