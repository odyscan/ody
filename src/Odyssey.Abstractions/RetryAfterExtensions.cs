namespace Odyssey.Abstractions;

/// <summary>Reads the <c>Retry-After</c> header as the moment a caller may come back.</summary>
public static class RetryAfterExtensions
{
    extension(HttpResponseMessage response)
    {
        /// <summary>
        /// The earliest moment the server says a retry may succeed, from a delay in seconds or an HTTP date; null when
        /// it said nothing. A delay is measured from <paramref name="timeProvider"/>: pass the clock the result is
        /// compared to.
        /// </summary>
        public DateTimeOffset? RetryAfterInstant(TimeProvider timeProvider)
        {
            if (response.Headers.RetryAfter is not { } retryAfter)
                return null;

            if (retryAfter.Delta is { } delta)
                return timeProvider.GetUtcNow() + delta;

            return retryAfter.Date;
        }
    }
}
