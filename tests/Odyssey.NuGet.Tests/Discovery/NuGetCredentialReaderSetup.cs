using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

internal static class NuGetCredentialReaderSetup
{
    internal const string FeedUrl = "https://pkgs.company.com/nuget/v3/index.json";

    internal const string Repo = "repo";

    internal const string AncestorConfig = "nuget.config";
    internal const string InRepoConfig = "repo/nuget.config";
    internal const string UserConfig = "home/NuGet/NuGet.Config";

    internal static NuGetCredentialReader CreateReader(
        IReadOnlyDictionary<string, string> files,
        string? userConfigDirectory = null,
        CredentialHostAllowlist? allowlist = null,
        CapturingLogger<NuGetCredentialReader>? logger = null,
        params (string Name, string? Value)[] env)
    {
        var map = env.ToDictionary(e => e.Name, e => e.Value, StringComparer.Ordinal);
        return new NuGetCredentialReader(
            new FakeFileSystem(files),
            new CredentialTrustPolicy(allowlist ?? CredentialHostAllowlist.Empty),
            logger ?? new CapturingLogger<NuGetCredentialReader>(),
            userConfigDirectory: userConfigDirectory,
            environmentLookup: name => map.TryGetValue(name, out var value) ? value : null);
    }
}
