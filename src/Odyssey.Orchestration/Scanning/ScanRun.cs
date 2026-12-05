using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// One call of <see cref="ScanPipeline.ExecuteScanAsync"/>: the integration the caller asked for, which progress
/// and logs name, its target as the store loaded it, and whom it tells. <c>CheckAdvisories</c> is false offline.
/// </summary>
internal sealed record ScanRun(
    Guid IntegrationId,
    ScanTarget Target,
    IScanProgressReporter Progress,
    bool CheckAdvisories);
