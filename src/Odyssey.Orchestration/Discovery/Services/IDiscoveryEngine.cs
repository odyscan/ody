using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Discovery.Models;

namespace Odyssey.Orchestration.Discovery.Services;

/// <summary>
/// Walks the repository once through the chosen <see cref="IDiscoveryFileProvider"/> and runs each ecosystem
/// discoverer over the files. Returns one integration per <c>(ecosystem, identifier)</c>, plus the transitive
/// packages the lock files resolve.
/// </summary>
public interface IDiscoveryEngine
{
    Task<RepositoryDiscovery> DiscoverAsync(DiscoveryRequest request, CancellationToken ct = default);
}
