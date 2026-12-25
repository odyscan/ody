using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>Hands out the integrations of a scan that runs several at once, and writes its progress lines in turn.</summary>
internal sealed class RunningIntegrations(IReadOnlyList<InventoryEntry> integrations, OutputContext context)
{
    private readonly Lock _lock = new();
    private readonly SortedSet<int> _running = [];
    private int _started;

    /// <summary>The next integration, by its place in the list, with its progress line written.</summary>
    public int StartNext()
    {
        lock (_lock)
        {
            var index = _started++;
            _running.Add(index);
            ScanProgressLines.Integration(context, _started, integrations.Count, integrations[index]);
            return index;
        }
    }

    public void WriteFailure(InventoryEntry entry, string message)
    {
        lock (_lock)
        {
            ScanProgressLines.IntegrationFailed(context, entry, message);
        }
    }

    public void End(int index)
    {
        lock (_lock)
        {
            _running.Remove(index);
            if (_running.Count > 0)
            {
                ScanProgressLines.StillRunning(context, _started, integrations.Count, integrations[_running.Min]);
            }
        }
    }
}
