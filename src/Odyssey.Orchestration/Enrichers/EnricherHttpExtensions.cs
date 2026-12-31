using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using System.Net;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>Sends a GitHub fetch and sorts a failure into transient or terminal, alike for both GitHub enrichers.</summary>
/// <remarks>
/// Internal because it reads GitHub's own headers. A third-party enricher wants the public
/// <see cref="RetryAfterExtensions.RetryAfterInstant"/>, which reads the standard one.
/// </remarks>
internal static class EnricherHttpExtensions
{
    /// <summary>
    /// The longest stated wait taken at face value. Without it, one bad header (a date in year 9999) would
    /// silence a source for good. An hour covers GitHub's quota window.
    /// </summary>
    private static readonly TimeSpan MaxCredibleWait = TimeSpan.FromHours(1);

    /// <summary>The range <see cref="DateTimeOffset.FromUnixTimeSeconds"/> accepts; outside it, it throws.</summary>
    private const long MinUnixSeconds = -62135596800;
    private const long MaxUnixSeconds = 253402300799;

    extension(HttpClient httpClient)
    {
        /// <summary>
        /// Sends the request; the caller disposes the response, of any status, and checks it with
        /// <see cref="IsTransientFailure"/>. <paramref name="operation"/> names the fetch, already redacted.
        /// </summary>
        /// <exception cref="TransientHttpRequestException">The request never got an answer.</exception>
        internal async Task<HttpResponseMessage> SendOrThrowOnWireFailureAsync(
            HttpRequestMessage request, string operation, CancellationToken cancellationToken)
        {
            try
            {
                return await httpClient.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                throw new TransientHttpRequestException($"{operation} failed with a network error.", ex);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TransientHttpRequestException($"{operation} timed out.", ex);
            }
        }
    }

    extension(HttpResponseMessage response)
    {
        /// <summary>Whether GitHub's primary quota is spent: <c>X-RateLimit-Remaining: 0</c>.</summary>
        internal bool QuotaDrained()
            => response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining)
                && remaining.FirstOrDefault() == "0";

        /// <summary>
        /// Whether a retry may succeed: a 429, any 5xx, or a 403 with a rate-limit signal. GitHub's primary
        /// quota sends a 403 with <c>X-RateLimit-Remaining: 0</c>; its secondary limit sends a 403 with
        /// <c>Retry-After</c>. A plain 403 is a real "forbidden", such as a private repo without a token.
        /// </summary>
        internal bool IsTransientFailure()
        {
            var code = (int)response.StatusCode;
            if (code == 429 || code >= 500)
                return true;

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                if (response.QuotaDrained())
                    return true;

                return response.Headers.TryGetValues("Retry-After", out _);
            }

            return false;
        }

        /// <summary>
        /// Whether GitHub refused for asking too often. Unlike <see cref="IsTransientFailure"/> it leaves
        /// out a 5xx, which a token would not have prevented.
        /// </summary>
        internal bool IsRateLimited()
            => response.StatusCode == HttpStatusCode.TooManyRequests
                || (response.StatusCode == HttpStatusCode.Forbidden && response.IsTransientFailure());

        /// <summary>
        /// Warns when GitHub rate-limits an anonymous request: one scan can spend the anonymous quota, and
        /// empty release notes would otherwise have no visible cause. An authenticated request logs at
        /// debug, since only waiting helps.
        /// </summary>
        internal void LogRateLimit(AuthCredential credential, ILogger logger, string source)
        {
            if (!response.IsRateLimited())
                return;

            OdysseyMetrics.GitHubEnrichmentRateLimits.Add(
                1, new KeyValuePair<string, object?>("outcome", credential.IsAnonymous ? "anonymous" : "authenticated"));

            if (credential.IsAnonymous)
            {
                logger.LogWarning(
                    "GitHub rate-limited an anonymous request for {Source}. With a token, GitHub allows "
                    + "{AuthenticatedLimit} requests an hour instead of {AnonymousLimit}.",
                    source, AmbientGitHubToken.AuthenticatedHourlyLimit, AmbientGitHubToken.AnonymousHourlyLimit);
            }
            else
            {
                logger.LogDebug("GitHub rate-limited an authenticated request for {Source}", source);
            }
        }

        /// <summary>
        /// Throws, with a retry hint, when the response is a <see cref="IsTransientFailure"/>, after
        /// <see cref="LogRateLimit"/>. One step so no caller skips the log or the hint. <paramref name="subject"/>
        /// names what was being fetched, already redacted.
        /// </summary>
        /// <exception cref="TransientHttpRequestException">The response was rate-limited or a 5xx.</exception>
        internal void ThrowIfTransient(
            AuthCredential credential, ILogger logger, string subject, TimeProvider timeProvider)
        {
            response.LogRateLimit(credential, logger, subject);
            response.ThrowIfTransient("GitHub", subject, timeProvider);
        }

        /// <summary>The same for a <paramref name="host"/> other than GitHub, whose limits a GitHub token does not lift.</summary>
        /// <exception cref="TransientHttpRequestException">The response was rate-limited or a 5xx.</exception>
        internal void ThrowIfTransient(string host, string subject, TimeProvider timeProvider)
        {
            if (!response.IsTransientFailure())
                return;

            throw new TransientHttpRequestException(
                $"{host} answered {(int)response.StatusCode} for {subject}: rate-limited or a temporary error.",
                retryAfter: response.RetryAfterHint(timeProvider));
        }

        /// <summary>
        /// When to retry: the <c>Retry-After</c> time, else the reset time of a spent primary quota, capped
        /// at <see cref="MaxCredibleWait"/>. <c>null</c> means retry now.
        /// </summary>
        /// <remarks>The reset header comes on every response, so it is read only when the quota is spent; else
        /// one bad gateway would park a healthy source for up to an hour.</remarks>
        internal DateTimeOffset? RetryAfterHint(TimeProvider timeProvider)
        {
            var ceiling = timeProvider.GetUtcNow() + MaxCredibleWait;

            if (response.RetryAfterInstant(timeProvider) is { } stated)
                return Capped(stated);

            if (response.QuotaDrained()
                && response.Headers.TryGetValues("X-RateLimit-Reset", out var reset)
                && long.TryParse(reset.FirstOrDefault(), out var epochSeconds)
                && epochSeconds is >= MinUnixSeconds and <= MaxUnixSeconds)
            {
                return Capped(DateTimeOffset.FromUnixTimeSeconds(epochSeconds));
            }

            return null;

            DateTimeOffset Capped(DateTimeOffset hint) => hint > ceiling ? ceiling : hint;
        }
    }
}
