using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>What one <c>--identifier</c> glob of a <c>track</c> / <c>untrack</c> run matched.</summary>
internal sealed record TrackingPatternCount(string Identifier, int Matched, int Changed, int AlreadyInState)
{
    /// <summary>Counts the rows of <paramref name="matched"/>, the whole run's matches, that this glob hits.</summary>
    public static TrackingPatternCount Of(string pattern, IReadOnlyList<InventoryEntry> matched, bool tracked)
    {
        var glob = new DiscoveryFilter([], pattern);
        var rows = matched.Where(e => glob.Matches(e.Ecosystem, e.Identifier)).ToList();
        var changed = rows.Count(e => e.IsTracked != tracked);
        return new TrackingPatternCount(pattern, rows.Count, changed, rows.Count - changed);
    }
}
