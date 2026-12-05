namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Base for <see cref="IProjectFileDiscoverer"/>s. Implements <see cref="CanHandle"/> from
/// <see cref="FileNames"/> and <see cref="Extensions"/>, which the manifest pre-filter also reads.
/// </summary>
public abstract class ProjectFileDiscovererBase : IProjectFileDiscoverer
{
    /// <inheritdoc />
    public virtual ManifestRole Role => ManifestRole.DeclarationManifest;

    /// <inheritdoc />
    public virtual IReadOnlyCollection<string> FileNames => [];

    /// <inheritdoc />
    public virtual IReadOnlyCollection<string> Extensions => [];

    /// <inheritdoc />
    public virtual IReadOnlyCollection<string> AllowedDotDirectories => [];

    /// <inheritdoc />
    public bool CanHandle(string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return false;
        }

        var fileName = Path.GetFileName(filePath);
        foreach (var name in FileNames)
        {
            if (string.Equals(fileName, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var extension = Path.GetExtension(fileName);
        if (extension.Length == 0)
        {
            return false;
        }

        foreach (var ext in Extensions)
        {
            if (string.Equals(extension, ext, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public abstract Task<DiscoveryResult> DiscoverAsync(
        string fileContent,
        string filePath,
        CancellationToken cancellationToken);
}
