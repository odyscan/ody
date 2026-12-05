using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Tests.Scanning;

internal sealed class RecordingPreScanStep(Action<ScanTarget>? action = null) : IPreScanStep
{
    public bool Invoked { get; private set; }

    public Task RunAsync(ScanTarget target, IScanProgressReporter progressReporter, CancellationToken ct)
    {
        Invoked = true;
        action?.Invoke(target);
        return Task.CompletedTask;
    }
}
