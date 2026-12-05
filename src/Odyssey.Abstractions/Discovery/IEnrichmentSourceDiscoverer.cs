using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Reads package metadata and returns every URL in it (repository, project, homepage) as a labeled
/// <see cref="EnrichmentHint"/>, as is and on any host. The prober classifies and probes them.
/// </summary>
public interface IEnrichmentSourceDiscoverer : IEcosystemKeyed
{
    /// <summary>
    /// The URLs of package <paramref name="integrationId"/> on the feed at <paramref name="primarySourceUrl"/>, or
    /// null when it has none, including on a 404 or a refused anonymous read. <paramref name="credential"/> goes only
    /// to the feed's own origin. Throws when the metadata could not be read (network error, 5xx, 429, a refused
    /// credential, bad JSON): a caller records null as "found nothing", so a failure must not return it.
    /// </summary>
    Task<EnrichmentHint?> DiscoverAsync(
        string integrationId,
        string primarySourceUrl,
        AuthCredential credential,
        CancellationToken cancellationToken);
}
