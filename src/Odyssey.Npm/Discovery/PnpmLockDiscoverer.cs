using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using YamlDotNet.RepresentationModel;

namespace Odyssey.Npm.Discovery;

/// <summary>Discovers resolved npm package versions from <c>pnpm-lock.yaml</c>.</summary>
internal sealed class PnpmLockDiscoverer(ILogger<PnpmLockDiscoverer> logger) : ProjectFileDiscovererBase
{
    private const string LockFileType = "pnpm";

    public override ManifestRole Role => ManifestRole.ResolutionSnapshot;

    public override IReadOnlyCollection<string> FileNames { get; } = ["pnpm-lock.yaml"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken) =>
        Task.FromResult(NpmLockFileSnapshot.Discover(
            fileContent, filePath, LockFileType, logger, (content, metadata, integrations) =>
            {
                var yaml = BoundedYamlParser.Load(content);
                if (yaml.Documents.Count == 0
                    || yaml.Documents[0].RootNode is not YamlMappingNode root
                    || !root.Children.TryGetValue(new YamlScalarNode("packages"), out var packagesNode)
                    || packagesNode is not YamlMappingNode packages)
                {
                    return;
                }

                foreach (var entry in packages.Children)
                {
                    var key = ((YamlScalarNode)entry.Key).Value ?? string.Empty;
                    var (packageId, version) = ParsePackageKey(key);
                    if (packageId is null)
                        continue;

                    integrations.Add(new DiscoveredIntegration(
                        packageId, version, NpmEcosystem.Key, string.Empty, filePath, Metadata: metadata));
                }
            }));

    private static (string? PackageId, string? Version) ParsePackageKey(string key)
    {
        key = key.TrimStart('/');
        var atIndex = NpmPackageIdParser.FindVersionAt(key);
        if (atIndex <= 0)
            return (null, null);

        var packageId = key[..atIndex];
        var rawVersion = key[(atIndex + 1)..];
        var parenIndex = rawVersion.IndexOf('(');
        var version = parenIndex >= 0 ? rawVersion[..parenIndex] : rawVersion;
        return (packageId, string.IsNullOrEmpty(version) ? null : version);
    }
}
