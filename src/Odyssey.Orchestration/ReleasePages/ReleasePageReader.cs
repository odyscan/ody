using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.Scanning;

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

    /// <summary>
    /// How long a page that may answer later is left alone before its one retry. Shorter than
    /// <see cref="SourceRecovery.UnstatedWait"/>, so the retry of a source reaches the page.
    /// </summary>
    private static readonly TimeSpan PauseBeforeRetry = TimeSpan.FromSeconds(5);

    /// <summary>Failures are kept too, so a host that is down costs two waits and not one per version.</summary>
    private readonly ExpiringCache<(string Url, bool IsRetry), (ReleasePageAnswer Answer, DateTimeOffset At)> _cache =
        new("release page", TimeSpan.FromMinutes(10), maxEntries: 20, logger, timeProvider);

    public async Task<ReleasePageAnswer> ReadAsync(Uri url, CancellationToken cancellationToken)
    {
        var (answer, at) = await ReadOnceAsync(url, isRetry: false, cancellationToken);
        if (answer.MayAnswerLater && timeProvider.GetUtcNow() - at >= PauseBeforeRetry)
            (answer, _) = await ReadOnceAsync(url, isRetry: true, cancellationToken);
        if (answer.MayAnswerLater)
            ReadGaps.Report();
        return answer;
    }

    private Task<(ReleasePageAnswer Answer, DateTimeOffset At)> ReadOnceAsync(
        Uri url, bool isRetry, CancellationToken cancellationToken) =>
        _cache.GetOrAddAsync(
            (url.GetLeftPart(UriPartial.Query), isRetry),
            async token => ((await FetchAsync(url, token), timeProvider.GetUtcNow()), true),
            cancellationToken);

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
