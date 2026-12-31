using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Reads the properties and target frameworks that <c>Directory.Build.props</c> gives its projects.</summary>
internal sealed class DirectoryBuildPropsDiscoverer(ILogger<DirectoryBuildPropsDiscoverer> logger) : ProjectFileDiscovererBase
{
    private readonly ILogger<DirectoryBuildPropsDiscoverer> _logger = logger;

    public override ManifestRole Role => ManifestRole.EnvironmentContext;

    public override IReadOnlyCollection<string> FileNames { get; } = ["Directory.Build.props"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(ReadInherited(fileContent, filePath));
    }

    private DiscoveryResult ReadInherited(string fileContent, string filePath)
    {
        if (string.IsNullOrWhiteSpace(fileContent))
            return DiscoveryResult.Empty;

        try
        {
            return DiscoveryResult.Empty with { Properties = MsBuildProperties.Read(XDocument.Parse(fileContent)) };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to parse '{FilePath}'; treating it as setting nothing for the projects below it.", filePath);
            return DiscoveryResult.Unparsed;
        }
    }
}
