namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>
/// Discovered integrations by ecosystem, with their state against the baseline and their tracking flags.
/// Built by <see cref="TrackingReviewBuilder"/> and edited by the interactive prompt.
/// </summary>
/// <param name="Groups">The ecosystem groups, ordered by ecosystem key.</param>
public sealed record TrackingReview(IReadOnlyList<EcosystemGroup> Groups)
{
    /// <summary>One <see cref="TrackingChange"/> per row whose tracking flipped.</summary>
    /// <param name="trackedAfter">Every integration the user left tracked. Any other row is untracked.</param>
    public IReadOnlyList<TrackingChange> ComputeChanges(
        IEnumerable<(string Ecosystem, string Identifier)> trackedAfter)
    {
        ArgumentNullException.ThrowIfNull(trackedAfter);

        var tracked = trackedAfter.ToHashSet();
        var changes = new List<TrackingChange>();

        foreach (var group in Groups)
        {
            foreach (var row in group.Rows)
            {
                var after = tracked.Contains((row.Ecosystem, row.Identifier));
                if (after != row.IsTracked)
                    changes.Add(new TrackingChange(row.Ecosystem, row.Identifier, after));
            }
        }

        return changes;
    }
}
