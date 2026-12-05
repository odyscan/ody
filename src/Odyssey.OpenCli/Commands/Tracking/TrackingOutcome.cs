using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>
/// The result of a <c>track</c> / <c>untrack</c> run. <see cref="Changed"/> is ordered by ecosystem then name.
/// <see cref="Patterns"/> follows the order the globs were given; a row two globs match counts under both.
/// </summary>
internal sealed record TrackingOutcome(
    bool Tracked,
    DiscoveryFilter Filter,
    IReadOnlyList<InventoryEntry> Changed,
    int MatchedCount,
    int AlreadyInState,
    IReadOnlyList<TrackingPatternCount> Patterns);
