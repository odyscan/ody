using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner.Tests.Fakes;

internal sealed class FakeReleaseNotesProvider(
    string? content = null, string url = "", EnrichmentKind kind = EnrichmentKind.RegistryMetadata) : INuGetReleaseNotesProvider
{
    public int CallCount { get; private set; }

    public Task<NuGetReleaseNotes?> GetReleaseNotesAsync(
        string serviceIndexUrl,
        string packageId,
        string version,
        AuthCredential credential,
        CancellationToken cancellationToken)
    {
        CallCount++;
        return Task.FromResult(content is null ? null : new NuGetReleaseNotes(content, url, kind));
    }
}
