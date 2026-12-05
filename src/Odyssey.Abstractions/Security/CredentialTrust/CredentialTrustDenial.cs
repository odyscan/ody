namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>The ways a feed may fail the credential trust gate.</summary>
public enum CredentialTrustDenial
{
    /// <summary>Not a denial: the feed may carry a credential.</summary>
    None = 0,

    /// <summary>The feed's host was introduced by the scanned repository and approved by nobody.</summary>
    UntrustedHost,

    /// <summary>The feed is not https, and nothing granted this host cleartext.</summary>
    InsecureScheme,

    /// <summary>
    /// The feed is neither http nor https, so no allowlist entry can help, unlike <see cref="InsecureScheme"/>.
    /// </summary>
    UnsupportedScheme,
}
