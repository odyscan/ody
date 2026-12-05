using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

internal sealed class PackagesConfigDiscoverer(ILogger<PackagesConfigDiscoverer> logger) : ProjectFileDiscovererBase
{
    private readonly ILogger<PackagesConfigDiscoverer> _logger = logger;

    public override IReadOnlyCollection<string> FileNames { get; } = ["packages.config"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileContent))
            return Task.FromResult(DiscoveryResult.Empty);

        try
        {
            var doc = XDocument.Parse(fileContent);
            var integrations = new List<DiscoveredIntegration>();

            foreach (var el in doc.Descendants("package"))
            {
                var id = (string?)el.Attribute("id");
                if (string.IsNullOrWhiteSpace(id)) continue;

                var rawVersion = (string?)el.Attribute("version");
                var tfm = (string?)el.Attribute("targetFramework");
                var (resolvedVersion, constraint, isFrozen) = VersionRangeResolver.Resolve(rawVersion);

                var pkg = new DiscoveredPackage(id, resolvedVersion, tfm is null ? [] : [tfm], constraint, isFrozen);
                integrations.Add(ToIntegration(pkg, filePath));
            }

            return Task.FromResult(new DiscoveryResult(integrations, IsSupported: true));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse packages.config file '{FilePath}'; skipping it.", filePath);
            return Task.FromResult(DiscoveryResult.Unparsed);
        }
    }

    private static DiscoveredIntegration ToIntegration(DiscoveredPackage pkg, string filePath) =>
        new(pkg.PackageId, pkg.ResolvedVersion, NuGetEcosystem.Key, string.Empty, filePath, pkg.Constraint, pkg.IsFrozen,
            NuGetOccurrenceMetadata.Create(pkg.TargetFrameworks));
}
