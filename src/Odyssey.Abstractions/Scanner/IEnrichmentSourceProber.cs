namespace Odyssey.Abstractions.Scanner;

/// <summary>Probes the URLs in an <see cref="EnrichmentHint"/> for enrichment sources.</summary>
public interface IEnrichmentSourceProber
{
    /// <summary>
    /// The sources found, ordered GitHub Releases, then changelog, then RSS. GitHub repositories yield releases and
    /// a changelog; other pages are searched for an RSS feed. A probe budget caps the requests.
    /// </summary>
    /// <exception cref="TransientHttpRequestException">A retry might fix a probe; nothing partial returns.</exception>
    Task<IReadOnlyList<DiscoveredEnrichmentSource>> ProbeAsync(
        EnrichmentHint hint,
        CancellationToken cancellationToken = default);
}
