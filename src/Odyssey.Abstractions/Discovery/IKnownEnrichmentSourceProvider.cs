using Odyssey.Abstractions.Scanner;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Supplies enrichment sources already known for an integration, so the resolver can skip probing online.
/// The default returns nothing. The resolver trusts any non-empty result, so an implementation serving
/// several callers must return only the current caller's sources.
/// </summary>
public interface IKnownEnrichmentSourceProvider
{
    /// <summary>The sources already known for the integration, or empty.</summary>
    Task<IReadOnlyList<DiscoveredEnrichmentSource>> GetKnownSourcesAsync(
        string ecosystem,
        string integrationName,
        CancellationToken cancellationToken);
}
