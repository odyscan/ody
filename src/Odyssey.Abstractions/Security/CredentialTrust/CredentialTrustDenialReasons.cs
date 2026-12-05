using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// The <c>outcome</c> tags of <see cref="OdysseyMetrics.CredentialResolveDenials"/>. Spelled out, so renaming
/// an enum member cannot break a dashboard.
/// </summary>
internal static class CredentialTrustDenialReasons
{
    /// <inheritdoc cref="CredentialTrustDenial.UntrustedHost"/>
    public const string UntrustedHost = "untrusted_host";

    /// <inheritdoc cref="CredentialTrustDenial.InsecureScheme"/>
    public const string InsecureScheme = "insecure_scheme";

    /// <inheritdoc cref="CredentialTrustDenial.UnsupportedScheme"/>
    public const string UnsupportedScheme = "unsupported_scheme";
}
