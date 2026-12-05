namespace Odyssey.NuGet.Scanner;

public interface INuGetSearchClient : INuGetPackageDetailsClient
{
    /// <summary>Searches the feed's <c>SearchQueryService</c>. Results come by relevance.</summary>
    Task<IReadOnlyList<NuGetPackageSearchResult>> SearchAsync(
        string query,
        int skip,
        int take,
        CancellationToken cancellationToken);
}
