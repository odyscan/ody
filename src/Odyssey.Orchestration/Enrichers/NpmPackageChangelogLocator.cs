using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// Finds the changelog an npm package ships with one jsDelivr listing of its files at that version. No repository
/// link and no GitHub quota needed.
/// </summary>
internal sealed partial class NpmPackageChangelogLocator(IHttpClientFactory httpClientFactory) : IPackageChangelogLocator
{
    /// <summary>A listing names every file in the package; a big one is a few hundred kilobytes.</summary>
    internal const int MaxListingBytes = 4 * 1024 * 1024;

    /// <inheritdoc/>
    public async Task<string?> FindAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken)
    {
        if (!IsPublicRegistry(registrySource.Url)
            || registrySource.PackageId is not { } name
            || !PackageNameRegex().IsMatch(name)
            || !VersionRegex().IsMatch(version))
        {
            return null;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"https://data.jsdelivr.com/v1/packages/npm/{name}@{version}?structure=flat");
        request.WithMaxResponseBytes(MaxListingBytes);
        using var response = await httpClientFactory.CreateClient(GitHubChangelogEnricher.HttpClientName)
            .SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var listing = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        var rootFiles = RootFiles(listing.RootElement);

        return ChangelogFileNames.All.FirstOrDefault(rootFiles.Contains) is { } file
            ? $"https://cdn.jsdelivr.net/npm/{name}@{version}/{file}"
            : null;
    }

    /// <summary>
    /// jsDelivr serves only the public registry, where a private package's name may belong to someone else's package.
    /// </summary>
    private static bool IsPublicRegistry(string url) =>
        url.TrimEnd('/').Equals(NpmEcosystem.DefaultRegistryUrl, StringComparison.OrdinalIgnoreCase);

    /// <summary>Files at the package root; one in a folder, such as a bundled dependency's, may be another package's.</summary>
    private static HashSet<string> RootFiles(JsonElement listing) =>
        listing.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array
            ? [.. files.EnumerateArray()
                .Select(f => f.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : string.Empty)
                .Where(n => n.LastIndexOf('/') == 0)
                .Select(n => n[1..])]
            : [];

    /// <summary>An npm name, scoped or not, which goes into the path as it is.</summary>
    [GeneratedRegex(@"^(@[A-Za-z0-9][A-Za-z0-9._~-]*/)?[A-Za-z0-9][A-Za-z0-9._~-]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PackageNameRegex();

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.+-]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionRegex();
}
