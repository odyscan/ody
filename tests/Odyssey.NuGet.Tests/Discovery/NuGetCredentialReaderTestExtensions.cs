using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery.Tests;

/// <summary>
/// Lets tests that don't check the refusal take just the credential. Kept off the shipped reader, where
/// dropping <see cref="CredentialResolution.Denial"/> is the mistake the type exists to prevent.
/// </summary>
internal static class NuGetCredentialReaderTestExtensions
{
    extension(NuGetCredentialReader reader)
    {
        public AuthCredential ResolveCredential(string startDirectory, string feedUrl, string repositoryRoot) =>
            reader.Resolve(startDirectory, feedUrl, RepositoryTrustRoot.AnchoredAt(repositoryRoot)).Credential;

        public CredentialResolution Resolve(string startDirectory, string feedUrl, string repositoryRoot) =>
            reader.Resolve(startDirectory, feedUrl, RepositoryTrustRoot.AnchoredAt(repositoryRoot));

        public SuggestedCredential? Suggest(string startDirectory, string feedUrl, string repositoryRoot) =>
            reader.Suggest(startDirectory, feedUrl, RepositoryTrustRoot.AnchoredAt(repositoryRoot));
    }
}
