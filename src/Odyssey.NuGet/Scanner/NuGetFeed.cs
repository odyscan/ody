using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;

namespace Odyssey.NuGet.Scanner;

/// <summary>One NuGet feed as one caller's credential reaches it; every client request goes through here.</summary>
/// <remarks>security: a URL on the service index's origin gets the credential and the <see cref="HttpClientName"/>
/// client. Any other URL, one the feed chose (a search host, a CDN, a <c>releaseNotes</c> link), goes without it on
/// <see cref="PublicFetchHttpClientName"/>, which refuses hosts that are not public addresses. NuGet.Protocol's
/// <c>SourceRepository</c> is not used: its HTTP stack had no address check, no response cap, and a cache keyed by
/// URL alone that could serve one user's private feed read to another.</remarks>
internal sealed class NuGetFeed(
    IHttpClientFactory httpClientFactory, string serviceIndexUrl, AuthCredential credential, ILogger logger)
{
    /// <summary>
    /// The client for the feed's own origin. Created per request, so a singleton caller never pins one handler.
    /// </summary>
    internal const string HttpClientName = nameof(NuGetFeed);

    /// <summary>The client for every URL off the feed's origin: no credential, public addresses only.</summary>
    internal const string PublicFetchHttpClientName = $"{nameof(NuGetFeed)}.PublicFetch";

    /// <summary><see cref="HttpClientName"/> with room and time for a whole package file.</summary>
    internal const string PackageHttpClientName = $"{nameof(NuGetFeed)}.Package";

    /// <summary><see cref="PublicFetchHttpClientName"/> with room and time for a whole package file.</summary>
    internal const string PublicPackageHttpClientName = $"{nameof(NuGetFeed)}.PublicPackage";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly AuthCredential _credential = credential;
    private readonly ILogger _logger = logger;

    public string ServiceIndexUrl { get; } = serviceIndexUrl;

    public Uri? ServiceIndexUri { get; } = Uri.TryCreate(serviceIndexUrl, UriKind.Absolute, out var serviceIndexUri) ? serviceIndexUri : null;

    /// <summary>What an answer from <paramref name="url"/> is kept under.</summary>
    public NuGetFeedRequest RequestFor(string url) => new(ServiceIndexUrl, _credential, url);

    /// <summary>Sends a GET, with the credential only when <paramref name="url"/> is on the service index's origin.</summary>
    /// <remarks>
    /// The whole body is buffered inside this call, so a size refusal throws here rather than at the next read.
    /// </remarks>
    public Task<HttpResponseMessage> SendAsync(string url, CancellationToken cancellationToken, int? maxResponseBytes = null) =>
        SendAsync(url, HttpClientName, PublicFetchHttpClientName, maxResponseBytes, cancellationToken);

    /// <summary>Downloads a package file, with the credential under the same rule as <see cref="SendAsync(string, CancellationToken, int?)"/>.</summary>
    public Task<HttpResponseMessage> DownloadPackageAsync(string url, CancellationToken cancellationToken) =>
        SendAsync(url, PackageHttpClientName, PublicPackageHttpClientName, maxResponseBytes: null, cancellationToken);

    private async Task<HttpResponseMessage> SendAsync(
        string url, string feedClient, string publicClient, int? maxResponseBytes, CancellationToken cancellationToken)
    {
        var sameOrigin = ServiceIndexUri is not null
            && Uri.TryCreate(url, UriKind.Absolute, out var target)
            && ServiceIndexUri.IsSameOriginAs(target);

        var httpClient = _httpClientFactory.CreateClient(sameOrigin ? feedClient : publicClient);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (sameOrigin)
            request.AttachScopedCredential(_credential, ServiceIndexUri, _logger);

        if (maxResponseBytes is { } cap)
            request.WithMaxResponseBytes(cap);

        return await httpClient.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Reads a feed document. A 404 returns null; any other failure throws <see cref="HttpRequestException"/>,
    /// naming the URL without its credential.
    /// </summary>
    public async Task<T?> GetJsonAsync<T>(string url, CancellationToken cancellationToken)
        where T : class =>
        (await GetSizedJsonAsync<T>(url, cancellationToken)).Document;

    /// <summary><see cref="GetJsonAsync"/> with the size of the document's body.</summary>
    public async Task<(T? Document, long Bytes)> GetSizedJsonAsync<T>(string url, CancellationToken cancellationToken)
        where T : class
    {
        using var response = await SendAsync(url, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return (null, 0);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"The NuGet feed returned {(int)response.StatusCode} ({response.ReasonPhrase}) for '{url.ToCredentialSafeUrl()}'.",
                inner: null,
                response.StatusCode);
        }

        var document = await response.Content.ReadFromJsonAsync<T>(NuGetSerializerOptions.Default, cancellationToken);
        return (document, response.Content.Headers.ContentLength ?? long.MaxValue);
    }
}
