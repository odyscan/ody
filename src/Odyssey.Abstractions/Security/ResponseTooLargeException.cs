namespace Odyssey.Abstractions.Security;

/// <summary>
/// Thrown when a response body is over its client's byte cap. Final, unlike a transient failure: it does not derive
/// from <see cref="HttpRequestException"/>, which enrichers retry, so catch it by name. <paramref name="requestUri"/>
/// is already stripped of credentials. <paramref name="observedBytes"/> is the declared <c>Content-Length</c> when
/// refused before reading, else one past the cap.
/// </summary>
public sealed class ResponseTooLargeException(string requestUri, int maxBytes, long observedBytes)
    : Exception(
        $"Response from '{requestUri}' is over the {maxBytes} byte limit for this client " +
        $"(at least {observedBytes} bytes).")
{
    public int MaxBytes { get; } = maxBytes;

    /// <summary>A <c>long</c>, since a declared <c>Content-Length</c> can pass <see cref="int.MaxValue"/>.</summary>
    public long ObservedBytes { get; } = observedBytes;
}
