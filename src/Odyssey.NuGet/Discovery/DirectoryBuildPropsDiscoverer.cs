using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Reads what a project inherits from its nearest <c>Directory.Build.props</c>.</summary>
/// <remarks>
/// The target frameworks come as a <c>;</c>-joined list such as <c>net8.0;net9.0</c>. MSBuild imports only the
/// nearest props, so one with no literal framework, or that cannot be parsed, yields the empty string and its
/// projects inherit nothing from farther up.
/// </remarks>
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
            return DiscoveryResult.ForEnvironmentContext(string.Empty);

        try
        {
            var doc = XDocument.Parse(fileContent);
            return DiscoveryResult.ForEnvironmentContext(string.Join(';', doc.ExtractLiteralTargetFrameworks())) with
            {
                Properties = MsBuildProperties.Read(doc),
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to parse '{FilePath}'; treating it as setting nothing for the projects below it.", filePath);
            return DiscoveryResult.ForEnvironmentContext(string.Empty) with { ParseFailed = true };
        }
    }
}
