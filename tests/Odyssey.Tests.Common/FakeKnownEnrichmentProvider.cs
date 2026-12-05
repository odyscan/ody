using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Tests.Common;

/// <summary>Knows no enrichment sources for any integration.</summary>
public sealed class FakeKnownEnrichmentProvider : IKnownEnrichmentSourceProvider
{
    public Task<IReadOnlyList<DiscoveredEnrichmentSource>> GetKnownSourcesAsync(
        string ecosystem, string integrationName, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DiscoveredEnrichmentSource>>([]);
}
