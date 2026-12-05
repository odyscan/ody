using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>Discovers resolved npm package versions from <c>package-lock.json</c> (v2 and v3 format).</summary>
internal sealed class PackageLockDiscoverer(ILogger<PackageLockDiscoverer> logger) : ProjectFileDiscovererBase
{
    private const string NodeModulesPrefix = "node_modules/";

    private const string LockFileType = "npm";

    public override ManifestRole Role => ManifestRole.ResolutionSnapshot;

    public override IReadOnlyCollection<string> FileNames { get; } = ["package-lock.json"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken) =>
        Task.FromResult(NpmLockFileSnapshot.Discover(
            fileContent, filePath, LockFileType, logger, (content, metadata, integrations) =>
            {
                using var doc = JsonDocument.Parse(content, ManifestBounds.Json);
                if (!doc.RootElement.TryGetProperty("packages", out var packages))
                    return;

                foreach (var entry in packages.EnumerateObject())
                {
                    if (ExtractPackageId(entry.Name) is not { } packageId)
                        continue;

                    var version = entry.Value.TryGetProperty("version", out var versionProp)
                        ? versionProp.GetString()
                        : null;

                    integrations.Add(new DiscoveredIntegration(
                        packageId, version, NpmEcosystem.Key, string.Empty, filePath, Metadata: metadata));
                }
            }));

    private static string? ExtractPackageId(string entryKey)
    {
        var lastIndex = entryKey.LastIndexOf(NodeModulesPrefix, StringComparison.Ordinal);
        if (lastIndex < 0)
            return null;

        var id = entryKey[(lastIndex + NodeModulesPrefix.Length)..];
        return string.IsNullOrEmpty(id) ? null : id;
    }
}
