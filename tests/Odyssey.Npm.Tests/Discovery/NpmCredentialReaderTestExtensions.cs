using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery.Tests;

internal static class NpmCredentialReaderTestExtensions
{
    extension(NpmCredentialReader reader)
    {
        public AuthCredential ResolveCredential(string startDirectory, string feedUrl, string repositoryRoot) =>
            reader.Resolve(startDirectory, feedUrl, RepositoryTrustRoot.AnchoredAt(repositoryRoot)).Credential;

        public CredentialResolution Resolve(string startDirectory, string feedUrl, string repositoryRoot) =>
            reader.Resolve(startDirectory, feedUrl, RepositoryTrustRoot.AnchoredAt(repositoryRoot));

        public SuggestedCredential? Suggest(string startDirectory, string feedUrl, string repositoryRoot) =>
            reader.Suggest(startDirectory, feedUrl, RepositoryTrustRoot.AnchoredAt(repositoryRoot));
    }
}
