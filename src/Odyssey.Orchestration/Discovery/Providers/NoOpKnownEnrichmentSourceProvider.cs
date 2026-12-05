using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Discovery.Providers;

/// <summary>Knows no sources, so the resolver always probes online. A host with stored sources can replace it.</summary>
internal sealed class NoOpKnownEnrichmentSourceProvider : IKnownEnrichmentSourceProvider
{
    public Task<IReadOnlyList<DiscoveredEnrichmentSource>> GetKnownSourcesAsync(
        string ecosystem,
        string integrationName,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DiscoveredEnrichmentSource>>([]);
}
