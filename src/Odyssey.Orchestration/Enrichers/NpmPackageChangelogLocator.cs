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
/// link and no GitHub quota needed. Only packages on the public registry are looked up: jsDelivr serves no other,
/// and a private package's name may belong to someone else's public one.
/// </summary>
internal sealed partial class NpmPackageChangelogLocator(IHttpClientFactory httpClientFactory, TimeProvider timeProvider)
    : IPackageChangelogLocator
{
    /// <summary>What messages call the host of package files and their listings.</summary>
    internal const string HostName = "jsDelivr";

    /// <summary>A listing names every file in the package; a big one is a few hundred kilobytes.</summary>
    internal const int MaxListingBytes = 4 * 1024 * 1024;

    /// <inheritdoc/>
    public async Task<string?> FindAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken)
    {
        if (!NpmEcosystem.IsPublicRegistry(registrySource.Url)
            || registrySource.PackageId is not { } name
            || !PackageNameRegex().IsMatch(name)
            || !VersionRegex().IsMatch(version))
        {
            return null;
        }

        HashSet<string> rootFiles;
        try
        {
            rootFiles = await ListRootFilesAsync(name, version, cancellationToken);
        }
        catch (ResponseTooLargeException)
        {
            return null;
        }

        return ChangelogFileNames.All
            .Select(candidate => rootFiles.TryGetValue(candidate, out var listed) ? listed : null)
            .FirstOrDefault(file => file is not null) is { } file
            ? $"https://cdn.jsdelivr.net/npm/{name}@{version}/{file}"
            : null;
    }

    private async Task<HashSet<string>> ListRootFilesAsync(string name, string version, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"https://data.jsdelivr.com/v1/packages/npm/{name}@{version}?structure=flat");
        request.WithMaxResponseBytes(MaxListingBytes);
        using var response = await httpClientFactory.CreateClient(GitHubChangelogEnricher.HttpClientName)
            .SendOrThrowOnWireFailureAsync(request, $"The jsDelivr file listing of {name} {version}", cancellationToken);

        if (IsNotServed(response.StatusCode))
            return [];
        response.ThrowIfTransient(HostName, $"the file listing of {name} {version}", timeProvider);
        response.EnsureSuccessStatusCode();

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var listing = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        return RootFiles(listing.RootElement);
    }

    /// <summary>
    /// A package or version jsDelivr does not serve: 403 is one over its size limit, 410 one it no longer serves.
    /// </summary>
    private static bool IsNotServed(HttpStatusCode status) =>
        status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Gone;

    /// <summary>
    /// Files at the package root, matched ignoring case; one in a folder, such as a bundled dependency's, may be
    /// another package's.
    /// </summary>
    private static HashSet<string> RootFiles(JsonElement listing) =>
        listing.ValueKind == JsonValueKind.Object
        && listing.TryGetProperty("files", out var files)
        && files.ValueKind == JsonValueKind.Array
            ? new(
                files.EnumerateArray()
                    .Select(f => f.ValueKind == JsonValueKind.Object && f.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
                        ? n.GetString()
                        : null)
                    .OfType<string>()
                    .Where(n => n.LastIndexOf('/') == 0)
                    .Select(n => n[1..]),
                StringComparer.OrdinalIgnoreCase)
            : [];

    /// <summary>An npm name, scoped or not, which goes into the path as it is.</summary>
    [GeneratedRegex(@"^(@[A-Za-z0-9][A-Za-z0-9._~-]*/)?[A-Za-z0-9][A-Za-z0-9._~-]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PackageNameRegex();

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.+-]*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionRegex();
}
