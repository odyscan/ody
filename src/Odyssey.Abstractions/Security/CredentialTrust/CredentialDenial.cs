namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// A credential the trust gate refused, as data the scan can group and report, unlike the warning it logs.
/// <paramref name="Host"/> is the punycode host, which is what an allowlist entry must name.
/// </summary>
public sealed record CredentialDenial(
    string Host,
    string DeclaringConfigPath,
    CredentialTrustDenial Reason);
