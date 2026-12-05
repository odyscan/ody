using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

/// <summary>Finds a feed's V3 resources through its service index and returns clients for them.</summary>
public interface INuGetServiceIndex
{
    Task<INuGetRegistrationClient> GetRegistrationClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken);

    /// <summary>Returns a client for the <c>SearchQueryService</c> resource.</summary>
    /// <exception cref="NuGetFeedCapabilityException">The feed has no <c>SearchQueryService</c>.</exception>
    Task<INuGetSearchClient> GetSearchClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns a details client backed by the Registration resource alone, for feeds with no search service.
    /// </summary>
    /// <exception cref="NuGetFeedCapabilityException">The feed has no Registration resource.</exception>
    Task<INuGetPackageDetailsClient> GetMetadataClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the Registration base URL, such as <c>https://api.nuget.org/v3/registrations2-semver2/</c>.
    /// </summary>
    /// <exception cref="NuGetFeedCapabilityException">The feed has no <c>RegistrationsBaseUrl</c>.</exception>
    Task<string> GetRegistrationsBaseUrlAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken);
}
