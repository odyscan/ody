namespace Odyssey.NuGet.Scanner;

/// <summary>Client for the NuGet V3 Registration resource, which holds each version's full metadata.</summary>
public interface INuGetRegistrationClient
{
    /// <summary>Includes prerelease and unlisted versions. Always asks the feed.</summary>
    Task<IReadOnlyList<NuGetVersionMetadata>> GetAllVersionsAsync(
        string packageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns one version of the package, reading only the registration pages whose bounds can hold it, or the ones
    /// read lately; null when the feed does not hold that version.
    /// </summary>
    Task<NuGetVersionMetadata?> GetVersionAsync(
        string packageId,
        string version,
        CancellationToken cancellationToken);

    /// <summary>
    /// The URL of a version's catalog entry, read as <see cref="GetVersionAsync"/> reads a version. Empty when the feed
    /// does not hold the version or names no entry.
    /// </summary>
    Task<string> FindCatalogEntryUrlAsync(
        string packageId,
        string version,
        CancellationToken cancellationToken);
}
