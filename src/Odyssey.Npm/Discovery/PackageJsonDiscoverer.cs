using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Discovers npm packages declared in one <c>package.json</c>. Workspace members are not followed: each
/// nested <c>package.json</c> is discovered on its own.
/// </summary>
internal sealed class PackageJsonDiscoverer(
    ILogger<PackageJsonDiscoverer> logger) : ProjectFileDiscovererBase
{
    private static readonly string[] DependencyKeys =
    [
        "dependencies",
        "devDependencies",
        "peerDependencies",
        "optionalDependencies"
    ];

    public override IReadOnlyCollection<string> FileNames { get; } = ["package.json"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileContent))
            return Task.FromResult(DiscoveryResult.Empty);

        try
        {
            using var doc = JsonDocument.Parse(fileContent, ManifestBounds.Json);
            var root = doc.RootElement;

            return Task.FromResult(new DiscoveryResult(CollectDependencies(root, filePath), IsSupported: true));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to parse package.json at '{FilePath}'; skipping it.", filePath);
            return Task.FromResult(DiscoveryResult.Unparsed);
        }
    }

    /// <summary>
    /// Each package as its first section declares it, plus any other exact version a later section declares. A later
    /// range names no version to check, and would unfreeze a package pinned by the first.
    /// </summary>
    private static List<DiscoveredIntegration> CollectDependencies(JsonElement root, string sourceFilePath)
    {
        var integrations = new List<DiscoveredIntegration>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var seenVersions = new HashSet<(string Name, string? Version)>();
        foreach (var key in DependencyKeys)
        {
            if (!root.TryGetProperty(key, out var section))
                continue;

            var metadata = NpmOccurrenceMetadata.Section(key);

            foreach (var dep in section.EnumerateObject())
            {
                var spec = dep.Value.GetString();
                var (resolvedVersion, constraint, isFrozen) = NpmVersionConstraintResolver.Resolve(spec);
                var isFirst = seen.Add(dep.Name);
                var isNewVersion = seenVersions.Add((dep.Name, resolvedVersion));
                if (!isFirst && (resolvedVersion is null || !isNewVersion))
                    continue;

                integrations.Add(new DiscoveredIntegration(
                    dep.Name, resolvedVersion, NpmEcosystem.Key, string.Empty, sourceFilePath, constraint, isFrozen,
                    metadata));
            }
        }

        return integrations;
    }
}
