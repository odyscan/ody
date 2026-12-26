using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner;

namespace Odyssey.Npm.PublicApi;

/// <summary>Gets the file a registry names for a version, once: a slow host may already have taken minutes.</summary>
/// <remarks>security: the registry picks the URL. One on the registry's own origin gets the credential. Any other goes
/// without it on <see cref="PublicClientName"/>, which refuses hosts that are not public addresses.</remarks>
internal sealed class NpmPackageDownloader(
    IHttpClientFactory httpClientFactory, IOptions<NpmScannerOptions> options, ILogger<NpmPackageDownloader> logger)
{
    /// <summary>The client for the registry's own origin.</summary>
    internal const string ClientName = "NpmPackage";

    /// <summary>The client for every other host: no credential, public addresses only.</summary>
    internal const string PublicClientName = "NpmPublicPackage";

    /// <summary>The package file, or null when <paramref name="tarball"/> is not a web address or has none.</summary>
    /// <exception cref="PackageFileException">It is too big.</exception>
    public async Task<byte[]?> DownloadAsync(SourceDescriptor registry, string version, string? tarball, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(tarball, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)
            || !Uri.TryCreate(registry.Url, UriKind.Absolute, out var origin))
        {
            logger.LogInformation("The registry names no usable package file for {PackageId}@{Version}.", registry.PackageId, version);
            return null;
        }

        var isSameOrigin = origin.IsSameOriginAs(url);
        var client = httpClientFactory.CreateClient(isSameOrigin ? ClientName : PublicClientName);
        try
        {
            using var response = await client.SendWithRetriesAsync(
                NewRequest, HttpCompletionOption.ResponseContentRead, options.Value, logger, cancellationToken, retriesTimeouts: false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(cancellationToken);
        }
        catch (ResponseTooLargeException ex)
        {
            throw PackageFileException.TooBig(version, ex);
        }

        HttpRequestMessage NewRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (isSameOrigin)
                request.AttachScopedCredential(registry.Credential, origin, logger);
            return request;
        }
    }
}
