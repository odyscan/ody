namespace Odyssey.Abstractions.Scanner;

/// <summary>A host rate-limited the request, or an earlier one and its wait has not passed.</summary>
public sealed class HostRateLimitedException(string host)
    : HttpRequestException($"'{host}' is rate-limiting requests.", null, System.Net.HttpStatusCode.TooManyRequests)
{
    /// <summary>The host that rate-limited the request.</summary>
    public string Host { get; } = host;
}
