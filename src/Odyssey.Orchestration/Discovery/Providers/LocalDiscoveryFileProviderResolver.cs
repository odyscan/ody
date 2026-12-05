using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.Orchestration.Discovery.Models;

namespace Odyssey.Orchestration.Discovery.Providers;

/// <summary>The fallback resolver: claims any request with no <see cref="DiscoveryRequest.SourceKind"/>.</summary>
/// <remarks>
/// It reads any path the process can, so it must never take a string a remote caller supplied. A request
/// that names a source kind never lands here; one that names none comes from the CLI's own command line.
/// </remarks>
public sealed class LocalDiscoveryFileProviderResolver(
    ManifestFilter filter,
    ILogger<LocalDiscoveryFileProvider> logger) : IDiscoveryFileProviderResolver
{
    public bool CanResolve(DiscoveryRequest request) => request.SourceKind is null;

    public IDiscoveryFileProvider Create(DiscoveryRequest request)
        => new LocalDiscoveryFileProvider(request.Source, filter, logger);
}
