using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Finds the GitHub page that compares two versions of a package.</summary>
public interface ICompareLinkFinder
{
    /// <summary>
    /// The link from <paramref name="fromVersion"/> to <paramref name="toVersion"/> in the first repository of
    /// <paramref name="sources"/> that has both, by tag or by the commit the registry records. A failed lookup
    /// never throws, and is marked (<see cref="CompareLink.CouldNotLook"/>) when no link was found.
    /// </summary>
    Task<CompareLink> FindAsync(
        IReadOnlyList<ConfiguredSource> sources, string fromVersion, string toVersion, CancellationToken cancellationToken);
}
