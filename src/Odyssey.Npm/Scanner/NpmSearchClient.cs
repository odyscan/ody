using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;

namespace Odyssey.Npm.Scanner;

/// <summary>Calls npm's <c>GET {registryUrl}/-/v1/search?text={query}&amp;size={take}</c>.</summary>
internal sealed class NpmSearchClient(
    HttpClient httpClient,
    NpmRegistryClient registryClient,
    ILogger<NpmSearchClient> logger,
    IOptions<NpmScannerOptions> options) : INpmSearchClient
{
    private const string UnscopedSentinel = "unscoped";

    public async Task<IReadOnlyList<NpmPackageSearchResult>> SearchAsync(
        string registryUrl,
        string query,
        int take,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var url = BuildSearchUrl(registryUrl, query, take);
        var logUrl = url.ToCredentialSafeUrl();
        logger.LogDebug("Searching npm registry at '{Url}'", logUrl);

        using var response = await httpClient.SendWithRetriesAsync(
            NewRequest, HttpCompletionOption.ResponseContentRead, options.Value, logger, cancellationToken);
        response.EnsureSuccessStatusCode();

        var apiResponse = await response.Content
            .ReadFromJsonAsync<NpmSearchApiResponse>(NpmSerializerOptions.Default, cancellationToken);

        if (apiResponse?.Objects is null)
            return [];

        return apiResponse.Objects
            .Select(o => MapToResult(o.Package))
            .ToList();

        HttpRequestMessage NewRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            credential.ApplyTo(request);
            return request;
        }
    }

    public async Task<NpmPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        string registryUrl,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var packument = await registryClient.GetFullPackumentAsync(
            registryUrl, packageId, credential, cancellationToken);

        if (packument is null)
            return null;

        var latestVersion = packument.DistTags?.GetValueOrDefault("latest");
        IReadOnlyDictionary<string, string>? engines = null;
        string? versionLicense = null;

        if (latestVersion is not null && packument.ReadVersion(latestVersion, logger) is { } versionDoc)
        {
            engines = versionDoc.EngineRanges();
            versionLicense = versionDoc.License;
        }

        return new NpmPackageDetailsResult(
            PackageId: packument.Name ?? packageId,
            Scope: packageId.NpmScope(),
            Description: packument.Description,
            Version: latestVersion,
            License: versionLicense ?? packument.License,
            Keywords: packument.Keywords ?? [],
            Author: packument.Maintainers?.FirstOrDefault(maintainer => maintainer.Name is not null)?.Name,
            HomepageUrl: packument.Homepage,
            RepositoryUrl: CleanRepositoryUrl(packument.Repository?.Url),
            RepositoryType: packument.Repository?.Type,
            NpmUrl: BuildNpmUrl(registryUrl, packageId),
            Engines: engines);
    }

    private static string BuildSearchUrl(string registryUrl, string query, int take)
    {
        var encodedQuery = Uri.EscapeDataString(query);
        return $"{registryUrl.TrimEnd('/')}/-/v1/search?text={encodedQuery}&size={take}";
    }

    private static NpmPackageSearchResult MapToResult(NpmSearchPackage pkg) => new(
        PackageId: pkg.Name,
        Scope: NormalizeScope(pkg.Scope),
        Description: pkg.Description,
        Version: pkg.Version,
        Keywords: pkg.Keywords ?? [],
        Author: pkg.Author?.Name,
        NpmUrl: pkg.Links?.Npm,
        HomepageUrl: pkg.Links?.Homepage,
        RepositoryUrl: pkg.Links?.Repository);

    private static string? NormalizeScope(string? scope) =>
        string.IsNullOrEmpty(scope) || scope == UnscopedSentinel ? null : scope;

    private static string? CleanRepositoryUrl(string? url)
    {
        if (url is null) return null;
        var cleaned = url.StartsWith("git+", StringComparison.OrdinalIgnoreCase) ? url[4..] : url;

        const string sshGitHub = "ssh://git@github.com";
        if (cleaned.StartsWith(sshGitHub, StringComparison.OrdinalIgnoreCase))
        {
            var rest = cleaned[sshGitHub.Length..].TrimStart('/', ':');
            cleaned = $"https://github.com/{rest}";
        }

        return cleaned.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? cleaned[..^4] : cleaned;
    }

    private static string? BuildNpmUrl(string registryUrl, string packageId)
    {
        if (!registryUrl.TrimEnd('/').Equals(NpmEcosystem.DefaultRegistryUrl, StringComparison.OrdinalIgnoreCase))
            return null;

        if (!packageId.TryToUrlPath(out var path))
            return null;

        const string encodedAt = "%40";
        if (path.StartsWith(encodedAt, StringComparison.Ordinal))
            path = string.Concat("@", path.AsSpan(encodedAt.Length));

        return $"https://www.npmjs.com/package/{path}";
    }

    private sealed class NpmSearchApiResponse
    {
        [JsonPropertyName("objects")]
        public NpmSearchObject[]? Objects { get; init; }
    }

    private sealed class NpmSearchObject
    {
        [JsonPropertyName("package")]
        public NpmSearchPackage Package { get; init; } = new();
    }

    private sealed class NpmSearchPackage
    {
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        [JsonPropertyName("scope")]
        public string? Scope { get; init; }

        [JsonPropertyName("version")]
        public string? Version { get; init; }

        [JsonPropertyName("description")]
        public string? Description { get; init; }

        [JsonPropertyName("keywords")]
        public string[]? Keywords { get; init; }

        [JsonPropertyName("links")]
        public NpmSearchLinks? Links { get; init; }

        [JsonPropertyName("author")]
        public NpmSearchAuthor? Author { get; init; }
    }

    private sealed class NpmSearchLinks
    {
        [JsonPropertyName("npm")]
        public string? Npm { get; init; }

        [JsonPropertyName("homepage")]
        public string? Homepage { get; init; }

        [JsonPropertyName("repository")]
        public string? Repository { get; init; }
    }

    private sealed class NpmSearchAuthor
    {
        [JsonPropertyName("name")]
        public string? Name { get; init; }
    }
}
