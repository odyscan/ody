using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

internal interface INuGetReleaseNotesProvider
{
    /// <summary>Reads a version's <c>releaseNotes</c> from its catalog entry; the version is normalized.</summary>
    /// <returns>
    /// The inline text, or, when <c>releaseNotes</c> points to a file or a web page, what that says and its URL without
    /// credentials. Null when the field is absent or empty.
    /// </returns>
    Task<NuGetReleaseNotes?> GetReleaseNotesAsync(
        string serviceIndexUrl,
        string packageId,
        string version,
        AuthCredential credential,
        CancellationToken cancellationToken);
}
