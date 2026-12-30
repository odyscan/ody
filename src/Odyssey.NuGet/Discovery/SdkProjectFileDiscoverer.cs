using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

internal sealed class SdkProjectFileDiscoverer(ILogger<SdkProjectFileDiscoverer> logger) : ProjectFileDiscovererBase
{
    private readonly ILogger<SdkProjectFileDiscoverer> _logger = logger;
    internal static readonly string[] ProjectExtensions = [".csproj", ".vbproj", ".fsproj"];

    public override IReadOnlyCollection<string> Extensions => ProjectExtensions;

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
            var tfms = doc.ExtractLiteralTargetFrameworks();
            var metadata = NuGetOccurrenceMetadata.Create(tfms);
            var packages = ParsePackageReferences(doc, tfms);
            var integrations = packages.Select(p => ToIntegration(p, filePath, metadata)).ToList();
            return Task.FromResult(new DiscoveryResult(
                integrations, IsSupported: true, Properties: MsBuildProperties.Read(doc)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse SDK project file '{FilePath}'; skipping it.", filePath);
            return Task.FromResult(DiscoveryResult.Unparsed);
        }
    }

    private static IReadOnlyList<DiscoveredPackage> ParsePackageReferences(XDocument doc, IReadOnlyList<string> tfms)
    {
        var packages = new List<DiscoveredPackage>();

        foreach (var el in doc.Descendants("PackageReference"))
        {
            var id = (string?)el.Attribute("Include") ?? (string?)el.Attribute("Update");
            if (string.IsNullOrWhiteSpace(id)) continue;

            var rawVersion = Metadata(el, "Version") ?? Metadata(el, "VersionOverride");
            var (resolvedVersion, constraint, isFrozen) = VersionRangeResolver.Resolve(rawVersion);

            packages.Add(new DiscoveredPackage(id, resolvedVersion, tfms, constraint, isFrozen));
        }

        return packages;
    }

    private static string? Metadata(XElement reference, string name)
    {
        var value = (string?)reference.Attribute(name) ?? (string?)reference.Element(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static DiscoveredIntegration ToIntegration(DiscoveredPackage pkg, string filePath, JsonObject? metadata) =>
        new(pkg.PackageId, pkg.ResolvedVersion, NuGetEcosystem.Key, string.Empty, filePath, pkg.Constraint, pkg.IsFrozen,
            metadata);
}
