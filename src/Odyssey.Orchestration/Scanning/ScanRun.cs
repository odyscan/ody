using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// One call of <see cref="ScanPipeline.ExecuteScanAsync"/>: the integration the caller asked for, which progress
/// and logs name, its target as the store loaded it, and whom it tells. <c>Online</c> is false for <c>--no-enrichment</c>.
/// </summary>
internal sealed record ScanRun(
    Guid IntegrationId,
    ScanTarget Target,
    IScanProgressReporter Progress,
    bool Online);
