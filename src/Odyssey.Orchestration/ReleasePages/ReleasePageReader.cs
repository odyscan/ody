using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.ReleasePages;

/// <summary>
/// Fetches the web pages that releases link to, never with a credential. A page is not a source: a failure is logged
/// and charged to no one.
/// </summary>
internal sealed class ReleasePageReader(
    IHttpClientFactory httpClientFactory, ILogger<ReleasePageReader> logger, TimeProvider timeProvider)
{
    internal const string HttpClientName = nameof(ReleasePageReader);

    /// <summary>Fits a page that lists every version of a long-lived project; Cypress's is close to 2 MB.</summary>
    internal const int MaxPageBytes = 4 * 1024 * 1024;

    /// <summary>Failures are kept too, so a host that is down costs one wait and not one per version.</summary>
    private readonly ExpiringCache<string, ReleasePageAnswer> _cache =
        new("release page", TimeSpan.FromMinutes(10), maxEntries: 20, logger, timeProvider);

    public async Task<ReleasePageAnswer> ReadAsync(Uri url, CancellationToken cancellationToken)
    {
        var answer = await _cache.GetOrAddAsync(
            url.GetLeftPart(UriPartial.Query),
            async token => (await FetchAsync(url, token), true),
            cancellationToken);
        if (answer.MayAnswerLater)
            ReadGaps.Report();
        return answer;
    }

    private async Task<ReleasePageAnswer> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        var safeUrl = url.AbsoluteUri.ToCredentialSafeUrl();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            using var response = await httpClientFactory.CreateClient(HttpClientName)
                .SendOrThrowOnWireFailureAsync(request, $"Release page fetch for {safeUrl}", cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("The release page {Url} answered {Status}.", safeUrl, (int)response.StatusCode);
                return response.IsTransientFailure() ? ReleasePageAnswer.NotNow : ReleasePageAnswer.Nothing;
            }

            var finalUrl = response.RequestMessage?.RequestUri ?? url;
            return Read(finalUrl, response.Content.Headers.ContentType, await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (TransientHttpRequestException ex) when (!ex.IsPublicAddressRefusal())
        {
            logger.LogInformation(ex, "The release page {Url} did not answer.", safeUrl);
            return ReleasePageAnswer.NotNow;
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogInformation(ex, "The release page {Url} could not be read.", safeUrl);
            return ReleasePageAnswer.Nothing;
        }
    }

    private static ReleasePageAnswer Read(Uri url, MediaTypeHeaderValue? type, string content)
    {
        var isHtml = type?.MediaType?.ToLowerInvariant() is "text/html" or "application/xhtml+xml"
            || content.AsSpan().TrimStart().StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase);
        return isHtml && ReleasePage.Parse(url, content) is { IsEmpty: false } page
            ? new ReleasePageAnswer(page, MayAnswerLater: false)
            : ReleasePageAnswer.Nothing;
    }
}
