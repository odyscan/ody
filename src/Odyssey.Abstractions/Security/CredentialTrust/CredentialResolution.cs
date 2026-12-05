namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>The result of one credential config walk: the credential, or the gate's refusal.</summary>
/// <remarks>
/// <see cref="AuthCredential.None"/> alone cannot tell "nothing declared" from "refused". A caller walking
/// several directories stops on a refusal, since every other walk would be refused for the same host.
/// </remarks>
public readonly record struct CredentialResolution(AuthCredential Credential, CredentialDenial? Denial)
{
    internal static CredentialResolution NotDeclared => new(AuthCredential.None, null);

    /// <summary>
    /// A declared credential the gate refused. Null throws, since it would read as "nothing declared".
    /// </summary>
    internal static CredentialResolution Refused(CredentialDenial denial)
    {
        ArgumentNullException.ThrowIfNull(denial);
        return new(AuthCredential.None, denial);
    }

    /// <summary>The credential a config declared and the gate allowed, which may be unusable.</summary>
    internal static CredentialResolution Declared(AuthCredential credential) => new(credential, null);
}
