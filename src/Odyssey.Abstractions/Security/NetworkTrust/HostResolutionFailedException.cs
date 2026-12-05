namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Thrown when a screened client could not resolve a host. Not a refusal: a resolver timeout says nothing
/// about the target, and a retry may succeed.
/// </summary>
public sealed class HostResolutionFailedException(string host)
    : HttpRequestException($"Could not resolve '{host}' to check it; not connecting.")
{
    internal string Host { get; } = host;
}
