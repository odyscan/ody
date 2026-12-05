using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Reads a feed's credential from one ecosystem's config, through <see cref="FeedCredentialSearch{TTier}"/>.
/// </summary>
public interface IFeedCredentialReader : IEcosystemKeyed
{
    /// <summary>The scheme used to send a secret a person types in for this ecosystem's feeds.</summary>
    CredentialScheme PromptScheme { get; }

    /// <inheritdoc cref="FeedCredentialSearch{TTier}.Resolve"/>
    CredentialResolution Resolve(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot);

    /// <inheritdoc cref="FeedCredentialSearch{TTier}.Suggest"/>
    SuggestedCredential? Suggest(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot);
}
