using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// One source as one leg of a scan sees it: the URL to poll and a credential scoped for that leg, or
/// <see cref="AuthCredential.None"/>. The enricher leg reaches third-party hosts, so its credential names no custom
/// header. <c>PackageId</c> is for ecosystems such as NuGet whose URL does not name the package.
/// </summary>
public sealed record SourceDescriptor(
    ScanSourceType Type,
    string Url,
    AuthCredential Credential,
    string? PackageId = null,
    Guid? SourceId = null
)
{
    /// <summary>
    /// <see cref="Url"/> without any embedded credential, for logs, span tags and exceptions. Never build a
    /// request from it.
    /// </summary>
    public string SafeUrl => Url.ToCredentialSafeUrl();
}
