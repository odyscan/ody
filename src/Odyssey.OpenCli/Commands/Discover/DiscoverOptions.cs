using Odyssey.Abstractions.Discovery.Tracking;

namespace Odyssey.OpenCli.Commands.Discover;

/// <summary>The flags of one <c>ody discover</c> run.</summary>
/// <param name="Prune">Delete integrations absent from this run's result (within the active scope).</param>
/// <param name="UntrackAbsent">Keep absent integrations but stop scanning them; conflicts with Prune.</param>
/// <param name="NoEnrichment">Skip the online enrichment-source resolution pass.</param>
internal sealed record DiscoverOptions(
    bool Prune,
    bool UntrackAbsent,
    bool NoEnrichment)
{
    /// <summary>Both <see cref="Prune"/> and <see cref="UntrackAbsent"/> are set, which the run refuses.</summary>
    public bool Conflicts => Prune && UntrackAbsent;

    /// <summary>What the run does with stored integrations it did not find.</summary>
    public AbsentResolution AbsentResolution =>
        Prune ? AbsentResolution.Prune
        : UntrackAbsent ? AbsentResolution.Untrack
        : AbsentResolution.Ignore;
}
