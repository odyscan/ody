using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>An enrichment source the scan stopped asking, so the scan summary can say so.</summary>
/// <param name="SourceType">What kind of source was parked.</param>
/// <param name="Reason"><see cref="EnrichmentEnding.RateLimited"/> or <see cref="EnrichmentEnding.Failing"/>.</param>
/// <param name="VersionsWithoutNotes">Versions left with no notes from any source, this one unanswered.</param>
public sealed record ParkedSource(ScanSourceType SourceType, EnrichmentEnding Reason, int VersionsWithoutNotes);
