using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// A credential from the developer's own config, offered to a person who decides whether to save it.
/// <paramref name="EnvironmentReference"/> is the reference the value was read through, such as
/// <c>${NPM_TOKEN}</c>, or empty when the value holds any other text, since that text is part of the secret.
/// </summary>
public sealed record SuggestedCredential(AuthCredential Credential, string ConfigPath, string EnvironmentReference)
{
    /// <summary>
    /// Whether to look for a suggestion for <paramref name="feedUrl"/>: only when a token would not cross
    /// the network in the clear. The host trust policy is skipped, because a person decides.
    /// </summary>
    internal static bool MayBeOfferedFor(string feedUrl, ILogger? logger) =>
        !string.IsNullOrEmpty(feedUrl)
        && CredentialTrustPolicy.TryParseFeedUrl(feedUrl, logger, out var feedUri)
        && !feedUri.SendsACredentialInTheClear();

    /// <summary>
    /// The suggestion for <paramref name="credential"/>, or null when it is anonymous. <paramref name="value"/> is
    /// the secret as the config writes it.
    /// </summary>
    internal static SuggestedCredential? From(
        AuthCredential credential, string configPath, string value, EnvironmentReferenceSyntax syntax) =>
        credential.IsAnonymous
            ? null
            : new SuggestedCredential(credential, configPath, value.IsSoleEnvironmentReference(syntax) ? value : string.Empty);
}
