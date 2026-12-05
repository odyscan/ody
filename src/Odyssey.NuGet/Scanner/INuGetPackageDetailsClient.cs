namespace Odyssey.NuGet.Scanner;

public interface INuGetPackageDetailsClient
{
    /// <summary>
    /// Reads one package from the Registration resource, which adds the license, target frameworks and
    /// repository that search lacks. Null when the package does not exist.
    /// </summary>
    Task<NuGetPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        CancellationToken cancellationToken);
}
