using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>
/// Reads .NET local tools from <c>.config/dotnet-tools.json</c>. Each key under <c>tools</c> is a package id
/// and its <c>version</c> is exact
/// (<see href="https://learn.microsoft.com/dotnet/core/tools/global-tools#install-a-local-tool">format</see>).
/// </summary>
internal sealed class DotnetToolsManifestDiscoverer(ILogger<DotnetToolsManifestDiscoverer> logger) : ProjectFileDiscovererBase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = ManifestBounds.MaxDepth,
    };

    private readonly ILogger<DotnetToolsManifestDiscoverer> _logger = logger;

    public override IReadOnlyCollection<string> FileNames { get; } = ["dotnet-tools.json"];

    public override IReadOnlyCollection<string> AllowedDotDirectories { get; } = [".config"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileContent))
        {
            return Task.FromResult(DiscoveryResult.Empty);
        }

        DotnetToolsManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<DotnetToolsManifest>(fileContent, JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse dotnet-tools manifest '{FilePath}'; skipping it.", filePath);
            return Task.FromResult(DiscoveryResult.Unparsed);
        }

        if (manifest?.Tools is null || manifest.Tools.Count == 0)
        {
            return Task.FromResult(new DiscoveryResult(Array.Empty<DiscoveredIntegration>(), IsSupported: true));
        }

        var integrations = new List<DiscoveredIntegration>(manifest.Tools.Count);
        foreach (var (toolId, entry) in manifest.Tools)
        {
            if (string.IsNullOrWhiteSpace(toolId))
            {
                continue;
            }
            integrations.Add(new DiscoveredIntegration(
                Identifier: toolId,
                Version: entry?.Version,
                Ecosystem: NuGetEcosystem.Key,
                SourceUrl: string.Empty,
                SourceFilePath: filePath));
        }

        return Task.FromResult(new DiscoveryResult(integrations, IsSupported: true));
    }

    private sealed class DotnetToolsManifest
    {
        public Dictionary<string, DotnetToolEntry?>? Tools { get; init; }
    }

    private sealed class DotnetToolEntry
    {
        public string? Version { get; init; }
    }
}
