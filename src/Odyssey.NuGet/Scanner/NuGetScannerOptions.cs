using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

internal sealed class NuGetScannerOptions
{
    /// <summary>
    /// The timeout of each request to a NuGet feed, not only registration reads. A failed request is not retried.
    /// </summary>
    public int RegistrationFetchTimeoutSeconds { get; set; } = 30;

    /// <summary>The timeout of one package file's download, long enough for the largest one on a slow connection.</summary>
    public int PackageDownloadTimeoutSeconds { get; set; } = 300;

    /// <summary>How many redirects the feed clients follow before giving up.</summary>
    public int MaxRedirects { get; set; } = CredentialRedirectHandler.DefaultMaxRedirects;
}
