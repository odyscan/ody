using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>
/// Reads resolved versions from <c>packages.lock.json</c>. They pin versions for other occurrences rather
/// than add occurrences of their own.
/// </summary>
internal sealed class PackagesLockDiscoverer(ILogger<PackagesLockDiscoverer> logger) : ProjectFileDiscovererBase
{
    public override ManifestRole Role => ManifestRole.ResolutionSnapshot;

    public override IReadOnlyCollection<string> FileNames { get; } = ["packages.lock.json"];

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
            if (!doc.RootElement.TryGetProperty("dependencies", out var dependencies) ||
                dependencies.ValueKind != JsonValueKind.Object)
            {
                return Task.FromResult(DiscoveryResult.Empty);
            }

            return Task.FromResult(new DiscoveryResult(ReadIntegrations(dependencies, filePath), IsSupported: true));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to parse packages.lock.json at '{FilePath}'; skipping it.", filePath);
            return Task.FromResult(DiscoveryResult.Unparsed);
        }
    }

    private static List<DiscoveredIntegration> ReadIntegrations(JsonElement dependencies, string filePath)
    {
        var seen = new HashSet<(string, string?)>();
        var integrations = new List<DiscoveredIntegration>();
        var frameworks = dependencies.EnumerateObject().Where(f => f.Value.ValueKind == JsonValueKind.Object);
        foreach (var framework in frameworks)
            AddFrameworkPackages(framework.Value, filePath, seen, integrations);

        return integrations;
    }

    private static void AddFrameworkPackages(
        JsonElement framework,
        string filePath,
        HashSet<(string, string?)> seen,
        List<DiscoveredIntegration> integrations)
    {
        foreach (var package in framework.EnumerateObject())
        {
            var resolved = package.Value.TryGetProperty("resolved", out var resolvedProp)
                ? resolvedProp.GetString()
                : null;

            if (string.IsNullOrEmpty(package.Name) || !seen.Add((package.Name, resolved)))
                continue;

            integrations.Add(
                new DiscoveredIntegration(package.Name, resolved, NuGetEcosystem.Key, string.Empty, filePath));
        }
    }
}
