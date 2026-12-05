namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Searches a NuGet V3 <c>SearchQueryService</c>, and reads package details from the Registration resource
/// when the feed has one.
/// </summary>
internal sealed class NuGetSearchClient(
    NuGetFeed feed, string searchUrl, NuGetPackageDetailsClient? details) : INuGetSearchClient
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<NuGetPackageSearchResult>> SearchAsync(
        string query,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var separator = searchUrl.Contains('?') ? '&' : '?';
        var url = $"{searchUrl}{separator}q={Uri.EscapeDataString(query)}&skip={skip}&take={take}&prerelease=false&semVerLevel=2.0.0";
        var response = await feed.GetJsonAsync<SearchResponse>(url, cancellationToken);

        return [.. (response?.Data ?? []).Select(p => new NuGetPackageSearchResult(
            PackageId: p.Id,
            Description: p.Description,
            Version: p.Version,
            TotalDownloads: p.TotalDownloads ?? 0L,
            Authors: SplitTrimmed(p.Authors, ','),
            IconUrl: p.IconUrl,
            ProjectUrl: p.ProjectUrl,
            Tags: SplitTrimmed(p.Tags, ' ')))];
    }

    /// <inheritdoc/>
    public async Task<NuGetPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        if (details is null)
        {
            throw new InvalidOperationException(
                $"{nameof(GetPackageDetailsAsync)} needs a Registration resource. " +
                $"Get the client from {nameof(INuGetServiceIndex)}.{nameof(INuGetServiceIndex.GetSearchClientAsync)} " +
                $"(search + metadata) or {nameof(INuGetServiceIndex)}.{nameof(INuGetServiceIndex.GetMetadataClientAsync)} " +
                "(metadata only).");
        }

        return await details.GetPackageDetailsAsync(packageId, cancellationToken);
    }

    internal static List<string> SplitTrimmed(IEnumerable<string> values, char separator) =>
        [.. values.SelectMany(v => v.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];
}
