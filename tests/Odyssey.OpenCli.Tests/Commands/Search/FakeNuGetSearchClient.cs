using Odyssey.NuGet.Scanner;

namespace Odyssey.OpenCli.Tests.Commands.Search;

internal sealed class FakeNuGetSearchClient : INuGetSearchClient
{
    private IReadOnlyList<NuGetPackageSearchResult> _searchResults = [];
    private NuGetPackageDetailsResult? _detailsResult;
    private Exception? _searchException;
    private Exception? _detailsException;

    public string? LastSearchQuery { get; private set; }

    public int LastSearchTake { get; private set; }

    public string? LastDetailsPackageId { get; private set; }

    public FakeNuGetSearchClient WithSearchResults(params NuGetPackageSearchResult[] results)
    {
        _searchResults = results;
        return this;
    }

    public FakeNuGetSearchClient WithDetails(NuGetPackageDetailsResult? details)
    {
        _detailsResult = details;
        return this;
    }

    public FakeNuGetSearchClient FailSearchWith(Exception exception)
    {
        _searchException = exception;
        return this;
    }

    public FakeNuGetSearchClient FailDetailsWith(Exception exception)
    {
        _detailsException = exception;
        return this;
    }

    public Task<IReadOnlyList<NuGetPackageSearchResult>> SearchAsync(
        string query,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        LastSearchQuery = query;
        LastSearchTake = take;
        cancellationToken.ThrowIfCancellationRequested();
        if (_searchException is not null)
        {
            return Task.FromException<IReadOnlyList<NuGetPackageSearchResult>>(_searchException);
        }
        return Task.FromResult(_searchResults);
    }

    public Task<NuGetPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        LastDetailsPackageId = packageId;
        cancellationToken.ThrowIfCancellationRequested();
        if (_detailsException is not null)
        {
            return Task.FromException<NuGetPackageDetailsResult?>(_detailsException);
        }
        return Task.FromResult(_detailsResult);
    }
}
