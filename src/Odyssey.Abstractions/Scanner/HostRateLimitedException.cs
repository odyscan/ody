namespace Odyssey.Abstractions.Scanner;

/// <summary>A host answered 429, or did earlier and its wait has not passed, so the request was not answered.</summary>
public sealed class HostRateLimitedException(string host)
    : HttpRequestException($"'{host}' is rate-limiting requests.", null, System.Net.HttpStatusCode.TooManyRequests)
{
    /// <summary>The host that rate-limited the request.</summary>
    public string Host { get; } = host;
}
