using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Reads Central Package Management versions from <c>Directory.Packages.props</c>.</summary>
internal sealed class DirectoryPackagesPropsDiscoverer(ILogger<DirectoryPackagesPropsDiscoverer> logger) : ProjectFileDiscovererBase
{
    private readonly ILogger<DirectoryPackagesPropsDiscoverer> _logger = logger;

    public override IReadOnlyCollection<string> FileNames { get; } = ["Directory.Packages.props"];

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

            foreach (var el in doc.Descendants("PackageVersion"))
            {
                var id = (string?)el.Attribute("Include");
                if (string.IsNullOrWhiteSpace(id)) continue;

                var rawVersion = (string?)el.Attribute("Version") ?? (string?)el.Element("Version");
                var (resolvedVersion, constraint, isFrozen) = VersionRangeResolver.Resolve(rawVersion);

                var pkg = new DiscoveredPackage(id, resolvedVersion, TargetFrameworks: [], constraint, isFrozen);
                integrations.Add(ToIntegration(pkg, filePath));
            }

            return Task.FromResult(new DiscoveryResult(
                integrations, IsSupported: true, Properties: MsBuildProperties.Read(doc)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse Directory.Packages.props file '{FilePath}'; skipping it.", filePath);
            return Task.FromResult(DiscoveryResult.Unparsed);
        }
    }

    private static DiscoveredIntegration ToIntegration(DiscoveredPackage pkg, string filePath) =>
        new(pkg.PackageId, pkg.ResolvedVersion, NuGetEcosystem.Key, string.Empty, filePath, pkg.Constraint, pkg.IsFrozen);
}
