using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Decides whether a request driven by untrusted input may reach a host, by resolving it and refusing any
/// internal address. Adds lookup and caching to <see cref="IpAddressExtensions"/>.
/// </summary>
public interface IPublicAddressGuard
{
    /// <summary>
    /// Screens <paramref name="host"/> at <paramref name="level"/>, returning the verdict and, when allowed,
    /// the checked addresses. Blocked when it resolves to nothing or to any refused address, since whoever
    /// controls the record picks which address a later lookup returns.
    /// </summary>
    ValueTask<AddressScreeningVerdict> ScreenAsync(
        string host, ScreeningLevel level, CancellationToken cancellationToken);

    /// <summary>
    /// Whether <paramref name="url"/> is an http(s) URL whose host passes screening at <paramref name="level"/>.
    /// A pre-check for skipping a candidate quietly; the connect-time screening from
    /// <see cref="CredentialSafeHttpClientBuilderExtensions"/> is what enforces. Pass the client's own level,
    /// or the two disagree.
    /// </summary>
    ValueTask<bool> SurvivesScreeningAsync(string url, ScreeningLevel level, CancellationToken cancellationToken);
}
