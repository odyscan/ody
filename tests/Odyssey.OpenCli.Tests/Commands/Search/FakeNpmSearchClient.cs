using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner;

namespace Odyssey.OpenCli.Tests.Commands.Search;

internal sealed class FakeNpmSearchClient : INpmSearchClient
{
    private IReadOnlyList<NpmPackageSearchResult> _searchResults = [];
    private NpmPackageDetailsResult? _detailsResult;
    private Exception? _searchException;
    private Exception? _detailsException;

    public string? LastSearchRegistry { get; private set; }

    public string? LastSearchQuery { get; private set; }

    public int LastSearchTake { get; private set; }

    public string? LastDetailsRegistry { get; private set; }

    public string? LastDetailsPackageId { get; private set; }

    public FakeNpmSearchClient WithSearchResults(params NpmPackageSearchResult[] results)
    {
        _searchResults = results;
        return this;
    }

    public FakeNpmSearchClient WithDetails(NpmPackageDetailsResult? details)
    {
        _detailsResult = details;
        return this;
    }

    public FakeNpmSearchClient FailSearchWith(Exception exception)
    {
        _searchException = exception;
        return this;
    }

    public FakeNpmSearchClient FailDetailsWith(Exception exception)
    {
        _detailsException = exception;
        return this;
    }

    public Task<IReadOnlyList<NpmPackageSearchResult>> SearchAsync(
        string registryUrl,
        string query,
        int take,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastSearchRegistry = registryUrl;
        LastSearchQuery = query;
        LastSearchTake = take;
        cancellationToken.ThrowIfCancellationRequested();
        if (_searchException is not null)
        {
            return Task.FromException<IReadOnlyList<NpmPackageSearchResult>>(_searchException);
        }
        return Task.FromResult(_searchResults);
    }

    public Task<NpmPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        string registryUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        LastDetailsPackageId = packageId;
        LastDetailsRegistry = registryUrl;
        cancellationToken.ThrowIfCancellationRequested();
        if (_detailsException is not null)
        {
            return Task.FromException<NpmPackageDetailsResult?>(_detailsException);
        }
        return Task.FromResult(_detailsResult);
    }
}
