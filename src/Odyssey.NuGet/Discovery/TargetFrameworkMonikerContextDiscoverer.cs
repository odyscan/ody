using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Reads the target frameworks a project inherits from its nearest <c>Directory.Build.props</c>.</summary>
/// <remarks>
/// They come as a <c>;</c>-joined list such as <c>net8.0;net9.0</c>. MSBuild imports only the nearest props, so
/// one with no literal framework, or that cannot be parsed, yields the empty string and its projects inherit
/// nothing from farther up.
/// </remarks>
internal sealed class TargetFrameworkMonikerContextDiscoverer(ILogger<TargetFrameworkMonikerContextDiscoverer> logger) : ProjectFileDiscovererBase
{
    private readonly ILogger<TargetFrameworkMonikerContextDiscoverer> _logger = logger;

    public override ManifestRole Role => ManifestRole.EnvironmentContext;

    public override IReadOnlyCollection<string> FileNames { get; } = ["Directory.Build.props"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(DiscoveryResult.ForEnvironmentContext(ReadInheritedTargetFrameworks(fileContent, filePath)));
    }

    private string ReadInheritedTargetFrameworks(string fileContent, string filePath)
    {
        if (string.IsNullOrWhiteSpace(fileContent))
            return string.Empty;

        try
        {
            return string.Join(';', XDocument.Parse(fileContent).ExtractLiteralTargetFrameworks());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to parse '{FilePath}'; treating it as setting no target framework for the projects below it.", filePath);
            return string.Empty;
        }
    }
}
