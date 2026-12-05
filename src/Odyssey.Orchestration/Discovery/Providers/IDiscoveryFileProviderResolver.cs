using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Discovery.Models;

namespace Odyssey.Orchestration.Discovery.Providers;

/// <summary>
/// Builds the <see cref="IDiscoveryFileProvider"/> for the sources it understands. The engine uses the first
/// resolver, in registration order, that claims the request; the local resolver is last, as the fallback.
/// </summary>
public interface IDiscoveryFileProviderResolver
{
    bool CanResolve(DiscoveryRequest request);

    /// <summary>Called only after <see cref="CanResolve"/> returned true.</summary>
    IDiscoveryFileProvider Create(DiscoveryRequest request);
}
