using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Extension point that runs before sources are scanned. A step may change a source's
/// <see cref="ScanSourceState.Url"/> or add a source; the pipeline saves both afterwards.
/// </summary>
public interface IPreScanStep
{
    Task RunAsync(ScanTarget target, IScanProgressReporter progressReporter, CancellationToken ct);
}
