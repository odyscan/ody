using System.Text;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

internal static class NpmCredentialReaderSetup
{
    internal const string FeedUrl = "https://npm.company.com/";

    internal const string Repo = "repo";

    internal const string InRepoNpmrc = "repo/.npmrc";
    internal const string AncestorNpmrc = ".npmrc";
    internal const string UserNpmrc = "home/.npmrc";

    internal static NpmCredentialReader CreateReader(
        IReadOnlyDictionary<string, string> files,
        string? userConfigDirectory = null,
        CredentialHostAllowlist? allowlist = null,
        CapturingLogger<NpmCredentialReader>? logger = null,
        params (string Name, string? Value)[] env)
    {
        var map = env.ToDictionary(e => e.Name, e => e.Value, StringComparer.Ordinal);
        return new NpmCredentialReader(
            new FakeFileSystem(files),
            new CredentialTrustPolicy(allowlist ?? CredentialHostAllowlist.Empty),
            logger ?? new CapturingLogger<NpmCredentialReader>(),
            userConfigDirectory: userConfigDirectory,
            environmentLookup: name => map.TryGetValue(name, out var value) ? value : null);
    }

    internal static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
}
