using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

public interface IIntegrationScanner
{
    /// <summary>Scans an integration's sources for new versions and their release notes.</summary>
    /// <remarks>
    /// Does not throw for a failed source. Instead, every source a detector ran on, and every enrichment
    /// source an enricher answered or failed for, gets an entry in <see cref="ScanResult.SourceOutcomes"/>:
    /// source health is charged only from that map.
    /// </remarks>
    Task<ScanResult> ScanAsync(ScanRequest request, CancellationToken cancellationToken = default);
}
