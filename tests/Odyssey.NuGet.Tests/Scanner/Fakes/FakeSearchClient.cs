namespace Odyssey.NuGet.Scanner.Tests.Fakes;

internal sealed class FakeSearchClient(
    IReadOnlyList<NuGetPackageSearchResult> results) : INuGetSearchClient
{
    public string? LastQuery { get; private set; }
    public int LastSkip { get; private set; }
    public int LastTake { get; private set; }

    public Task<IReadOnlyList<NuGetPackageSearchResult>> SearchAsync(
        string query,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        LastQuery = query;
        LastSkip = skip;
        LastTake = take;
        return Task.FromResult(results);
    }

    public Task<NuGetPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        CancellationToken cancellationToken) =>
        Task.FromResult<NuGetPackageDetailsResult?>(null);
}
