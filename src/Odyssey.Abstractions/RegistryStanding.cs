namespace Odyssey.Abstractions;

/// <summary>
/// Where a version stands with its registry right now, stored and sent as its <see cref="RegistryStandingExtensions"/>
/// word. A detector writes what its registry said (<see cref="Offered"/>, <see cref="Delisted"/>); the scan pipeline
/// writes what it did not say, which is only ever <see cref="Removed"/>.
/// </summary>
public enum RegistryStanding
{
    /// <summary>Still on offer: the registry lists it and a resolver may select it.</summary>
    Offered,

    /// <summary>
    /// Still installs by exact version, but nothing new selects it: a NuGet unlist, a PyPI or crates yank.
    /// </summary>
    Delisted,

    /// <summary>
    /// Installs fail: an npm unpublish or a takedown. Concluded from absence, and only when every detector
    /// listed the source and the feed is a known public one.
    /// </summary>
    Removed
}
