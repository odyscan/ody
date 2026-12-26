using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Npm.Scanner;

internal static class NpmHttpClientExtensions
{
    extension(HttpClient client)
    {
        /// <summary>
        /// Sends the request <paramref name="newRequest"/> builds, again up to <see cref="NpmScannerOptions.MaxRetryAttempts"/> times after a
        /// retryable status, a failed connection or, unless told not to, a timed-out attempt, waiting as <see cref="GetRetryDelay"/> says. The caller's own
        /// cancellation is never retried. Returns the last response, which the caller checks; throws <see cref="HttpRequestException"/>
        /// if the last attempt still failed to connect. <see cref="HttpCompletionOption.ResponseHeadersRead"/> streams a large body.
        /// </summary>
        internal async Task<HttpResponseMessage> SendWithRetriesAsync(
            Func<HttpRequestMessage> newRequest,
            HttpCompletionOption completion,
            NpmScannerOptions options,
            ILogger logger,
            CancellationToken cancellationToken,
            bool retriesTimeouts = true)
        {
            for (var attempt = 0; ; attempt++)
            {
                using var request = newRequest();
                var logUrl = request.RequestUri!.ToString().ToCredentialSafeUrl();
                var canRetry = attempt < options.MaxRetryAttempts;
                HttpResponseMessage response;
                try
                {
                    response = await client.SendAsync(request, completion, cancellationToken);
                }
                catch (Exception ex) when (canRetry && (ex is HttpRequestException || (retriesTimeouts && ex is OperationCanceledException))
                                           && ex.IsFailureNotCancellation(cancellationToken))
                {
                    var wait = GetRetryDelay(response: null, attempt, options.RetryDelayBaseMs, TimeProvider.System);
                    logger.LogInformation(
                        "npm registry request to '{Url}' failed ({Reason}). Retrying in {DelayMs}ms (attempt {Attempt}/{MaxAttempts}).",
                        logUrl, ex.Message, wait.TotalMilliseconds, attempt + 1, options.MaxRetryAttempts);
                    await Task.Delay(wait, cancellationToken);
                    continue;
                }

                LogRateLimitHeaders(logger, response, logUrl);
                if (!canRetry || !RetryableStatusCodes.Contains(response.StatusCode))
                    return response;

                var delay = GetRetryDelay(response, attempt, options.RetryDelayBaseMs, TimeProvider.System);
                logger.LogInformation(
                    "npm registry returned {StatusCode} for '{Url}'. Retrying in {DelayMs}ms (attempt {Attempt}/{MaxAttempts}).",
                    (int)response.StatusCode, logUrl, delay.TotalMilliseconds, attempt + 1, options.MaxRetryAttempts);
                response.Dispose();
                await Task.Delay(delay, cancellationToken);
            }
        }
    }

    private static readonly HashSet<HttpStatusCode> RetryableStatusCodes =
    [
        HttpStatusCode.RequestTimeout,
        HttpStatusCode.TooManyRequests,
        HttpStatusCode.ServiceUnavailable,
        HttpStatusCode.InternalServerError,
        HttpStatusCode.BadGateway,
        HttpStatusCode.GatewayTimeout
    ];

    /// <summary>
    /// What the registry's <c>Retry-After</c> asks for, in seconds or as a date, else the backoff
    /// <c>retryDelayBaseMs × 2^attempt</c>. With no response, the backoff alone.
    /// </summary>
    internal static TimeSpan GetRetryDelay(HttpResponseMessage? response, int attempt, int retryDelayBaseMs, TimeProvider timeProvider)
    {
        if (response?.RetryAfterInstant(timeProvider) is { } until)
        {
            var delay = until - timeProvider.GetUtcNow();
            return delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        }

        var ms = retryDelayBaseMs * (int)Math.Pow(2, attempt);
        return TimeSpan.FromMilliseconds(ms);
    }

    private static void LogRateLimitHeaders(ILogger logger, HttpResponseMessage response, string logUrl)
    {
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining))
            logger.LogDebug("npm registry X-RateLimit-Remaining={Remaining} for '{Url}'", string.Join(", ", remaining), logUrl);

        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var reset))
            logger.LogDebug("npm registry X-RateLimit-Reset={Reset} for '{Url}'", string.Join(", ", reset), logUrl);
    }
}
