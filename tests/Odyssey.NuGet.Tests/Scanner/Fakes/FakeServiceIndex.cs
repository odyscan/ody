using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner.Tests.Fakes;

internal sealed class FakeServiceIndex(
    INuGetRegistrationClient? client = null,
    INuGetSearchClient? searchClient = null,
    string? registrationsBaseUrl = null) : INuGetServiceIndex
{
    public string? LastUrl { get; private set; }
    public AuthCredential? LastCredential { get; private set; }

    public Task<INuGetRegistrationClient> GetRegistrationClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastUrl = serviceIndexUrl;
        LastCredential = credential;
        return Task.FromResult(client ?? (INuGetRegistrationClient)new FakeRegistrationClient([]));
    }

    public Task<INuGetSearchClient> GetSearchClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastUrl = serviceIndexUrl;
        LastCredential = credential;
        return Task.FromResult(searchClient ?? (INuGetSearchClient)new FakeSearchClient([]));
    }

    public Task<INuGetPackageDetailsClient> GetMetadataClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastUrl = serviceIndexUrl;
        LastCredential = credential;
        return Task.FromResult<INuGetPackageDetailsClient>(searchClient ?? new FakeSearchClient([]));
    }

    public Task<string> GetRegistrationsBaseUrlAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastUrl = serviceIndexUrl;
        LastCredential = credential;
        return Task.FromResult(
            registrationsBaseUrl ?? "https://api.nuget.org/v3/registrations2-semver2/");
    }
}
