namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// File names and extensions a walker should list beyond what the <see cref="IProjectFileDiscoverer"/>s
/// declare, such as config files a host reads itself or files a discoverer picks by content.
/// <see cref="IProjectFileDiscoverer.CanHandle"/> still has the final say.
/// </summary>
public interface IManifestPatternProvider
{
    /// <summary>Exact manifest file names, ignoring case, such as <c>package.json</c>.</summary>
    IReadOnlyCollection<string> ExactFileNames { get; }

    /// <summary>Manifest extensions with the leading dot, ignoring case, such as <c>.csproj</c>.</summary>
    IReadOnlyCollection<string> Extensions { get; }

    /// <summary>
    /// Manifest name prefixes, ignoring case, such as <c>.env.</c> for <c>.env.local</c>, whose
    /// "extension" is not a real one.
    /// </summary>
    IReadOnlyCollection<string> FileNamePrefixes => [];

    /// <summary>
    /// Dot-folders to walk into, ignoring case, such as <c>.config</c> for <c>dotnet-tools.json</c>. Walkers
    /// skip dot-folders otherwise.
    /// </summary>
    IReadOnlyCollection<string> AllowedDotDirectories { get; }
}
