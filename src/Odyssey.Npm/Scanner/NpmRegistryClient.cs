using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;

namespace Odyssey.Npm.Scanner;

/// <summary>Reads packuments and version documents from an npm registry.</summary>
/// <remarks>
/// The package id and version come from a scanned manifest, so each must reduce to one safe path segment
/// or the request is skipped. A 404 returns null. A failed connection, a timed-out attempt, and 408, 429, 500, 502,
/// 503 and 504 are retried up to <see cref="NpmScannerOptions.MaxRetryAttempts"/> times, honoring <c>Retry-After</c>; others throw.
/// </remarks>
internal sealed class NpmRegistryClient(
    HttpClient httpClient,
    ILogger<NpmRegistryClient> logger,
    IOptions<NpmScannerOptions> options)
{
    internal const string AbbreviatedAcceptHeader = "application/vnd.npm.install-v1+json";

    /// <summary>
    /// Cap for both packuments. The full one holds every version's metadata and readme, so a long-lived
    /// package's runs to tens of megabytes; a busy package's abbreviated one is not much smaller.
    /// </summary>
    internal const int MaxPackumentBytes = 64 * 1024 * 1024;

    /// <summary>Cap for one version's document, far smaller than a whole packument.</summary>
    internal const int MaxVersionDocumentBytes = 2 * 1024 * 1024;

    /// <summary>The full packument, with every version's metadata and the <c>time</c> map, or null on 404.</summary>
    internal Task<NpmFullPackument?> GetFullPackumentAsync(
        string registryUrl,
        string packageId,
        AuthCredential credential,
        CancellationToken cancellationToken) =>
        FetchFullPackumentAsync<NpmFullPackument>(registryUrl, packageId, credential, cancellationToken);

    /// <summary>Reads only the full packument's <c>time</c> map, the one npm document with publish dates.</summary>
    /// <returns>
    /// Version (plus "created" and "modified") to ISO-8601 time, or null on 404 or when there is no map.
    /// </returns>
    internal async Task<Dictionary<string, string>?> GetPublishTimesAsync(
        string registryUrl,
        string packageId,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        var packument = await FetchFullPackumentAsync<NpmPackumentTimes>(
            registryUrl, packageId, credential, cancellationToken);
        return packument?.Time;
    }

    /// <summary>The abbreviated packument, without readmes and other bulk fields, or null on 404.</summary>
    internal async Task<NpmAbbreviatedPackument?> GetAbbreviatedPackumentAsync(
        string registryUrl,
        string packageId,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        if (!TryBuildPackageUrl(registryUrl, packageId, out var url))
            return null;

        logger.LogDebug("Fetching abbreviated packument for '{PackageId}' from '{Url}'", packageId, url.ToCredentialSafeUrl());
        return await FetchJsonAsync<NpmAbbreviatedPackument>(
            url, credential, AbbreviatedAcceptHeader, maxResponseBytes: null, cancellationToken);
    }

    /// <summary>The document for one <paramref name="version"/>, or null on 404.</summary>
    internal async Task<NpmVersionDocument?> GetVersionMetadataAsync(
        string registryUrl,
        string packageId,
        string version,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        if (!TryBuildPackageUrl(registryUrl, packageId, out var packageUrl))
            return null;

        if (!version.TryToUrlPathSegment(out var versionSegment))
        {
            LogRefusedIdentifier(version);
            return null;
        }

        var url = $"{packageUrl}/{versionSegment}";
        logger.LogDebug(
            "Fetching version metadata for '{PackageId}@{Version}' from '{Url}'",
            packageId, version, url.ToCredentialSafeUrl());
        return await FetchJsonAsync<NpmVersionDocument>(
            url, credential, acceptHeader: null, MaxVersionDocumentBytes, cancellationToken);
    }

    private bool TryBuildPackageUrl(string registryUrl, string packageId, out string url)
    {
        if (NpmRegistryUrl.TryForPackage(registryUrl, packageId, out url))
            return true;

        LogRefusedIdentifier(packageId);
        return false;
    }

    private void LogRefusedIdentifier(string value) =>
        logger.LogWarning(
            "Skipping npm request: {Reason}", UriPathSegmentExtensions.UnusableSegmentMessage(value));

    private async Task<T?> FetchFullPackumentAsync<T>(
        string registryUrl,
        string packageId,
        AuthCredential credential,
        CancellationToken cancellationToken)
        where T : class
    {
        if (!TryBuildPackageUrl(registryUrl, packageId, out var url))
            return null;

        logger.LogDebug("Fetching full packument for '{PackageId}' from '{Url}'", packageId, url.ToCredentialSafeUrl());
        return await FetchJsonAsync<T>(url, credential, acceptHeader: null, maxResponseBytes: null, cancellationToken);
    }

    private async Task<T?> FetchJsonAsync<T>(
        string url,
        AuthCredential credential,
        string? acceptHeader,
        int? maxResponseBytes,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient.SendWithRetriesAsync(
            NewRequest, HttpCompletionOption.ResponseHeadersRead, options.Value, logger, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            logger.LogDebug("Package not found at '{Url}' (404).", url.ToCredentialSafeUrl());
            return default;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(NpmSerializerOptions.Default, cancellationToken);

        HttpRequestMessage NewRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            credential.ApplyTo(request);
            if (maxResponseBytes is { } cap)
                request.WithMaxResponseBytes(cap);
            if (acceptHeader is not null)
                request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
            return request;
        }
    }
}
