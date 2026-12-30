namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// A retryable HTTP failure: a 5xx, a timeout, a network error or a rate limit, so the caller can warn and retry
/// instead of recording "nothing found". <paramref name="message"/> is logged and shown as is, so the thrower must
/// keep credentials out of it.
/// </summary>
public sealed class TransientHttpRequestException(
    string message,
    Exception? innerException = null,
    DateTimeOffset? retryAfter = null)
    : Exception(message, innerException)
{
    /// <summary>
    /// The earliest moment a retry may succeed, from a <c>Retry-After</c> or a quota reset; null means no hint, as for
    /// a 5xx, which is worth retrying within seconds. It tells a blip from a quota: retrying GitHub while rate limited
    /// earns a stricter abuse limit.
    /// </summary>
    public DateTimeOffset? RetryAfter { get; } = retryAfter;
}
