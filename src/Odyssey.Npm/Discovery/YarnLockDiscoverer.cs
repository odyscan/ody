using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using YamlDotNet.RepresentationModel;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Discovers npm package versions from <c>yarn.lock</c>, in both the Yarn Berry (v2+, YAML) and the Yarn
/// Classic (v1) format. Workspace entries are skipped.
/// </summary>
internal sealed class YarnLockDiscoverer(ILogger<YarnLockDiscoverer> logger) : ProjectFileDiscovererBase
{
    private const string LockFileType = "yarn";
    private const string BerryMetadataKey = "__metadata";
    private const string ClassicVersionLinePrefix = "  version ";

    public override ManifestRole Role => ManifestRole.ResolutionSnapshot;

    public override IReadOnlyCollection<string> FileNames { get; } = ["yarn.lock"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken) =>
        Task.FromResult(NpmLockFileSnapshot.Discover(
            fileContent, filePath, LockFileType, logger, (content, metadata, integrations) =>
                integrations.AddRange(IsYarnBerry(content)
                    ? ParseYarnBerry(content, filePath, metadata)
                    : ParseYarnClassic(content, filePath, metadata))));

    private static bool IsYarnBerry(string content) =>
        content.Contains(BerryMetadataKey + ":", StringComparison.Ordinal);

    private static IReadOnlyList<DiscoveredIntegration> ParseYarnBerry(string content, string filePath, JsonObject metadata)
    {
        var yaml = BoundedYamlParser.Load(content);

        if (yaml.Documents.Count == 0)
            return [];

        var root = (YamlMappingNode)yaml.Documents[0].RootNode;
        var seen = new HashSet<(string, string?)>();
        var integrations = new List<DiscoveredIntegration>();

        foreach (var entry in root.Children)
        {
            var key = ((YamlScalarNode)entry.Key).Value ?? string.Empty;

            if (key == BerryMetadataKey || entry.Value is not YamlMappingNode entryMap || IsWorkspaceLink(entryMap))
                continue;

            var version = entryMap.Children.TryGetValue(new YamlScalarNode("version"), out var versionNode)
                ? ((YamlScalarNode)versionNode).Value
                : null;

            var packageId = ExtractPackageIdFromBerryKey(key);
            if (packageId is null || !seen.Add((packageId, version)))
                continue;

            integrations.Add(new DiscoveredIntegration(
                packageId, version, NpmEcosystem.Key, string.Empty, filePath, Metadata: metadata));
        }

        return integrations;
    }

    private static bool IsWorkspaceLink(YamlMappingNode entryMap) =>
        entryMap.Children.TryGetValue(new YamlScalarNode("linkType"), out var linkType)
        && ((YamlScalarNode)linkType).Value == "soft";

    private static string? ExtractPackageIdFromBerryKey(string key)
    {
        var specifier = key.Split(',')[0].Trim();
        var atIndex = specifier.LastIndexOf('@');
        if (atIndex <= 0)
            return null;

        return specifier[..atIndex];
    }

    private static IReadOnlyList<DiscoveredIntegration> ParseYarnClassic(string content, string filePath, JsonObject metadata)
    {
        var seen = new HashSet<(string, string)>();
        var integrations = new List<DiscoveredIntegration>();

        string? currentPackageId = null;

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');

            if (IsClassicEntryHeader(line))
            {
                var specifier = line.TrimEnd(':').Trim('"');
                var firstSpecifier = specifier.Split(',')[0].Trim().Trim('"');
                currentPackageId = ExtractPackageIdFromClassicSpecifier(firstSpecifier);
                continue;
            }

            if (currentPackageId is not null && line.StartsWith(ClassicVersionLinePrefix))
            {
                var version = line[ClassicVersionLinePrefix.Length..].Trim('"');

                if (seen.Add((currentPackageId, version)))
                {
                    integrations.Add(new DiscoveredIntegration(
                        currentPackageId, version, NpmEcosystem.Key, string.Empty, filePath, Metadata: metadata));
                }

                currentPackageId = null;
            }

            if (string.IsNullOrWhiteSpace(line))
                currentPackageId = null;
        }

        return integrations;
    }

    private static bool IsClassicEntryHeader(string line) =>
        line.Length > 0 && !line.StartsWith(' ') && !line.StartsWith('#') && line.EndsWith(':');

    private static string? ExtractPackageIdFromClassicSpecifier(string specifier)
    {
        if (string.IsNullOrEmpty(specifier))
            return null;

        var atIndex = NpmPackageIdParser.FindVersionAt(specifier);
        if (atIndex <= 0)
            return null;

        var rest = specifier[(atIndex + 1)..];
        return rest.StartsWith("workspace:", StringComparison.Ordinal) ? null : specifier[..atIndex];
    }
}
