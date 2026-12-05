using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner;

namespace Odyssey.OpenCli.Tests.Commands.Search;

internal sealed class FakeNuGetServiceIndex(INuGetSearchClient searchClient) : INuGetServiceIndex
{
    public string? LastServiceIndexUrl { get; private set; }

    public AuthCredential? LastCredential { get; private set; }

    public string? LastClientFactory { get; private set; }

    public Task<INuGetSearchClient> GetSearchClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastServiceIndexUrl = serviceIndexUrl;
        LastCredential = credential;
        LastClientFactory = nameof(GetSearchClientAsync);
        return Task.FromResult(searchClient);
    }

    public Task<INuGetPackageDetailsClient> GetMetadataClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastServiceIndexUrl = serviceIndexUrl;
        LastCredential = credential;
        LastClientFactory = nameof(GetMetadataClientAsync);
        return Task.FromResult<INuGetPackageDetailsClient>(searchClient);
    }

    public Task<INuGetRegistrationClient> GetRegistrationClientAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Search/details commands resolve INuGetSearchClient, not INuGetRegistrationClient.");

    public Task<string> GetRegistrationsBaseUrlAsync(
        string serviceIndexUrl,
        AuthCredential credential,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
