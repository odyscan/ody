namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// The environment-variable reference styles a config value may use. Set per ecosystem, so an npm token
/// holding <c>%word%</c> is not mistaken for an unset reference.
/// </summary>
[Flags]
public enum EnvironmentReferenceSyntax
{
    /// <summary>npm's <c>${NAME}</c>.</summary>
    Brace = 1,

    /// <summary>NuGet's and Windows' <c>%NAME%</c>.</summary>
    Percent = 2,

    All = Brace | Percent,
}
