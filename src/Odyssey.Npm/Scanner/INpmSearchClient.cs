using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Npm.Scanner;

public interface INpmSearchClient
{
    /// <summary>
    /// Searches <paramref name="registryUrl"/> for packages matching <paramref name="query"/>, most relevant
    /// first.
    /// </summary>
    Task<IReadOnlyList<NpmPackageSearchResult>> SearchAsync(
        string registryUrl,
        string query,
        int take,
        AuthCredential credential,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads a package's details from its packument, or null when the registry has no such package.
    /// <paramref name="packageId"/> is the full package name with its scope, such as <c>@angular/core</c>.
    /// </summary>
    Task<NpmPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        string registryUrl,
        AuthCredential credential,
        CancellationToken cancellationToken);
}
