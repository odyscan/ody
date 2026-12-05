using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// Follows GET and HEAD redirects itself, so no credential header follows a hop to another origin; after
/// <paramref name="maxRedirects"/> hops it returns the last 3xx. The primary handler must turn auto-redirect off: the
/// runtime's redirect keeps custom headers such as an API key. A cross-origin hop keeps only
/// <see cref="CrossOriginForwardableHeaders"/>, so a new credential header is safe by default.
/// </summary>
public sealed class CredentialRedirectHandler(
    ILogger<CredentialRedirectHandler> logger,
    int maxRedirects = CredentialRedirectHandler.DefaultMaxRedirects) : DelegatingHandler
{
    /// <summary>The default hop limit, well under the runtime's 50.</summary>
    public const int DefaultMaxRedirects = 10;

    private static readonly HashSet<HttpStatusCode> RedirectStatusCodes =
    [
        HttpStatusCode.MovedPermanently,
        HttpStatusCode.Found,
        HttpStatusCode.SeeOther,
        HttpStatusCode.TemporaryRedirect,
        HttpStatusCode.PermanentRedirect
    ];

    /// <summary>
    /// The only request headers kept across a cross-origin redirect; every other header, credentials included, is
    /// dropped. Public so a caller can refuse a custom credential header named like one of these.
    /// </summary>
    public static readonly IReadOnlySet<string> CrossOriginForwardableHeaders =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Accept",
            "Accept-Charset",
            "Accept-Encoding",
            "Accept-Language",
            "User-Agent",
        };

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var origin = request.RequestUri;

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (origin is null)
            return response;

        if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head)
            return ReturnUnfollowedRedirect(request, response, origin);

        return await FollowRedirectsAsync(request, response, origin, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> FollowRedirectsAsync(
        HttpRequestMessage request, HttpResponseMessage response, Uri origin, CancellationToken cancellationToken)
    {
        for (var hop = 0; hop < maxRedirects; hop++)
        {
            if (!IsRedirect(response) || response.Headers.Location is not { } location)
            {
                return response;
            }

            if (RedirectTarget(request.RequestUri!, location, origin) is not { } next)
                return response;

            var nextRequest = NextHop(request, origin, next);

            response.Dispose();
            request = nextRequest;
            response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        if (IsRedirect(response))
        {
            logger.LogWarning(
                "Stopped following redirects for {Origin} at the limit of {MaxRedirects} hops",
                origin.ToCredentialSafeOrigin(), maxRedirects);
            OdysseyMetrics.CredentialRedirects.Add(1, new KeyValuePair<string, object?>("outcome", "limit_reached"));
        }

        return response;
    }

    /// <summary>The HTTP(S) URL a redirect's <paramref name="location"/> points to, or null.</summary>
    private Uri? RedirectTarget(Uri current, Uri location, Uri origin)
    {
        Uri next;
        try
        {
            next = location.IsAbsoluteUri ? location : new Uri(current, location);
        }
        catch (UriFormatException ex)
        {
            logger.LogWarning(
                ex, "Redirect target '{Location}' from {FromHost} is not a valid URL; not following it",
                location, origin.Host);
            return null;
        }

        return next.IsHttpOrHttps() ? next : null;
    }

    private static bool IsRedirect(HttpResponseMessage response) =>
        RedirectStatusCodes.Contains(response.StatusCode);

    private HttpResponseMessage ReturnUnfollowedRedirect(
        HttpRequestMessage request, HttpResponseMessage response, Uri origin)
    {
        if (IsRedirect(response))
        {
            logger.LogWarning(
                "Not following a {Status} redirect for {Method} {Origin}: only GET and HEAD redirects are "
                + "followed. The caller gets the redirect as a failed response",
                (int)response.StatusCode, request.Method.Method, origin.ToCredentialSafeOrigin());
            OdysseyMetrics.CredentialRedirects.Add(
                1, new KeyValuePair<string, object?>("outcome", "unfollowed_method"));
        }

        return response;
    }

    private static void CopyOptions(HttpRequestMessage from, HttpRequestMessage to)
    {
        foreach (var (key, value) in from.Options)
            ((IDictionary<string, object?>)to.Options)[key] = value;
    }

    private static void CopyForwardableHeaders(HttpRequestMessage from, HttpRequestMessage to, bool crossOrigin)
    {
        foreach (var header in from.Headers)
        {
            if (crossOrigin && !CrossOriginForwardableHeaders.Contains(header.Key))
                continue;

            to.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    private HttpRequestMessage NextHop(HttpRequestMessage request, Uri origin, Uri next)
    {
        var crossOrigin = !origin.IsSameOriginAs(next);

        var nextRequest = new HttpRequestMessage(request.Method, next);
        CopyForwardableHeaders(request, nextRequest, crossOrigin);
        CopyOptions(request, nextRequest);

        if (crossOrigin)
        {
            logger.LogInformation(
                "Redirect leaves the credential's origin ({FromHost} -> {ToHost}); dropping the credential headers",
                origin.Host, next.Host);
            OdysseyMetrics.CredentialRedirects.Add(1, new KeyValuePair<string, object?>("outcome", "scrubbed"));
            Activity.Current?.SetTag("credential.redirect.scrubbed", true);
        }

        return nextRequest;
    }
}
