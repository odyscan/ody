namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Thrown when a screened client would connect to a refused address. Final; detect it with
/// <see cref="PublicAddressRefusalExtensions.IsPublicAddressRefusal"/>.
/// </summary>
public sealed class PublicAddressBlockedException(string host)
    : HttpRequestException($"Refusing to connect to '{host}': it does not resolve to a public address.")
{
    internal string Host { get; } = host;
}
