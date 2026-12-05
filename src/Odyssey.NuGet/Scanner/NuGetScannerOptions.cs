using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

internal sealed class NuGetScannerOptions
{
    /// <summary>
    /// The timeout of each request to a NuGet feed, not only registration reads. A failed request is not retried.
    /// </summary>
    public int RegistrationFetchTimeoutSeconds { get; set; } = 30;

    /// <summary>How many redirects the feed clients follow before giving up.</summary>
    public int MaxRedirects { get; set; } = CredentialRedirectHandler.DefaultMaxRedirects;
}
