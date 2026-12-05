using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Discovery;

/// <summary>A credential one tier of config declares for a feed, before any value in it is read as a secret.</summary>
/// <param name="ConfigPath">The file that declared it, named when the gate refuses it.</param>
/// <param name="Value">The secret as the file writes it, which may be an environment reference.</param>
/// <param name="Build">Reads the secret. Called only once the feed's host has passed the gate.</param>
public sealed record CredentialDeclaration(string ConfigPath, string Value, Func<AuthCredential> Build)
{
    public override string ToString() =>
        $"{nameof(CredentialDeclaration)} {{ {nameof(ConfigPath)} = {ConfigPath} }}";
}
