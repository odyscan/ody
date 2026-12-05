using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Reads the project's Node version from <c>.nvmrc</c> or <c>.node-version</c>. These files declare no
/// dependency; the npm discoverer puts the version on each occurrence below the file's directory.
/// </summary>
internal sealed class NodeVersionContextDiscoverer : ProjectFileDiscovererBase
{
    public override ManifestRole Role => ManifestRole.EnvironmentContext;

    public override IReadOnlyCollection<string> FileNames { get; } = [".nvmrc", ".node-version"];

    public override Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken)
    {
        var version = fileContent.Trim();
        return Task.FromResult(string.IsNullOrEmpty(version)
            ? DiscoveryResult.Empty
            : DiscoveryResult.ForEnvironmentContext(version));
    }
}
