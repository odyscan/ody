namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Parses one manifest file format, such as <c>.csproj</c> or <c>package.json</c>, and returns its dependencies.
/// <see cref="FileNames"/> and <see cref="Extensions"/> decide which files it claims, for both
/// <see cref="CanHandle"/> and the manifest pre-filter.
/// </summary>
public interface IProjectFileDiscoverer
{
    /// <summary>The role of the files this discoverer handles. Lock file discoverers override it.</summary>
    ManifestRole Role => ManifestRole.DeclarationManifest;

    /// <summary>Exact file names this discoverer parses, ignoring case.</summary>
    IReadOnlyCollection<string> FileNames => [];

    /// <summary>Extensions this discoverer parses, with the leading dot, ignoring case.</summary>
    IReadOnlyCollection<string> Extensions => [];

    /// <summary>
    /// Dot-folders that hold this discoverer's files, such as <c>.config</c> for <c>dotnet-tools.json</c>.
    /// </summary>
    IReadOnlyCollection<string> AllowedDotDirectories => [];

    /// <summary>Whether this discoverer handles the file, judged by its name alone.</summary>
    bool CanHandle(string filePath);

    /// <summary>
    /// The integrations in the file. Returns <see cref="DiscoveryResult.Unparsed"/> on a parse error
    /// instead of throwing. <paramref name="filePath"/> is relative to the scanned root, for
    /// <see cref="DiscoveredIntegration.SourceFilePath"/>.
    /// </summary>
    Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken);
}
