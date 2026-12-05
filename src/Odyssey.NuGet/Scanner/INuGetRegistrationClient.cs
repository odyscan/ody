namespace Odyssey.NuGet.Scanner;

/// <summary>Client for the NuGet V3 Registration resource, which holds each version's full metadata.</summary>
public interface INuGetRegistrationClient
{
    /// <summary>Includes prerelease and unlisted versions.</summary>
    Task<IReadOnlyList<NuGetVersionMetadata>> GetAllVersionsAsync(
        string packageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns one version of the package, reading only the registration pages whose bounds can hold it;
    /// null when the feed does not hold that version.
    /// </summary>
    Task<NuGetVersionMetadata?> GetVersionAsync(
        string packageId,
        string version,
        CancellationToken cancellationToken);
}
