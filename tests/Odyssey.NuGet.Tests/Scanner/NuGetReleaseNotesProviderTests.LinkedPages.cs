using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed partial class NuGetReleaseNotesProviderTests
{
    private const string PageUrl = "https://example.com/history";

    [Test]
    [Arguments(PageUrl)]
    [Arguments("See release notes at " + PageUrl)]
    public async Task GetReleaseNotesAsync_ReleaseNotesPointToAWebPage_ReturnsWhatThePageSaysAboutTheVersion(string releaseNotes)
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":" {{releaseNotes}} "}""");
        var pages = new FakeLinkedNotesReader(new LinkedNotes("### 1.0.0", PageUrl));
        var provider = CreateProvider(handler, out _, linkedNotes: pages);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsEqualTo(new NuGetReleaseNotes("### 1.0.0", PageUrl, EnrichmentKind.ChangelogSection));
        await Assert.That(pages.Asked).IsEquivalentTo([(releaseNotes, "1.0.0")]);
        await Assert.That(handler.RequestLog.Select(r => r.Url)).DoesNotContain(PageUrl);
    }
}
