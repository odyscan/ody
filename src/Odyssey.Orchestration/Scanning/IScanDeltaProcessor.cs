using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Rewrites a scan's deltas before the pipeline records them: a delta's <see cref="VersionDelta.VersionString"/>,
/// <see cref="VersionDelta.Metadata"/> or <see cref="VersionDelta.TransitionDirective"/>.
/// </summary>
/// <remarks>For ecosystem policy that needs every delta at once, which a per-transition
/// <see cref="Abstractions.Scanner.ITransitionEnricher"/> cannot see.</remarks>
public interface IScanDeltaProcessor
{
    /// <summary>The deltas to record: the input, rewritten as needed, in the same order.</summary>
    Task<IReadOnlyList<VersionDelta>> ProcessAsync(
        ScanDeltaContext context,
        IReadOnlyList<VersionDelta> deltas,
        CancellationToken ct);
}
