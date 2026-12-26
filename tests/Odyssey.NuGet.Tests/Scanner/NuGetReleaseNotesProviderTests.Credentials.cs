using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed partial class NuGetReleaseNotesProviderTests
{
    [Test]
    public async Task GetReleaseNotesAsync_SameOriginHops_AttachesCredential()
    {
        var handler = CatalogHandlerReturning("""{"releaseNotes":"Inline notes"}""");

        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(ApiKeyOf(handler, LeafUrl)).IsEqualTo(ApiKey);
        await Assert.That(ApiKeyOf(handler, CatalogEntryUrl)).IsEqualTo(ApiKey);
    }

    [Test]
    public async Task GetReleaseNotesAsync_CatalogEntryOnForeignHost_SendsNoCredentialThere()
    {
        const string foreignCatalogEntry = "https://evil.example/catalog/testpkg.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(LeafUrl, $$"""{"catalogEntry":"{{foreignCatalogEntry}}"}""")
            .AddResponse(foreignCatalogEntry, """{"releaseNotes":"Inline notes"}""");

        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(ApiKeyOf(handler, foreignCatalogEntry)).IsNull();
        await Assert.That(AuthorizationOf(handler, foreignCatalogEntry)).IsNull();
        await Assert.That(ApiKeyOf(handler, LeafUrl)).IsEqualTo(ApiKey);
    }

    [Test]
    public async Task GetReleaseNotesAsync_CatalogEntryOnForeignHost_SendsNoBearerAuthorizationThere()
    {
        const string foreignCatalogEntry = "https://evil.example/catalog/testpkg.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(LeafUrl, $$"""{"catalogEntry":"{{foreignCatalogEntry}}"}""")
            .AddResponse(foreignCatalogEntry, """{"releaseNotes":"Inline notes"}""");

        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", BearerCredential, CancellationToken.None);

        await Assert.That(AuthorizationOf(handler, foreignCatalogEntry)).IsNull();
        await Assert.That(AuthorizationOf(handler, LeafUrl)).IsEqualTo($"Bearer {BearerToken}");
    }

    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesHttpUrl_SendsNoCredentialButStillFollows()
    {
        const string cleartextNotesUrl = "http://evil.example/notes.txt";
        const string notesContent = "cleartext release notes";
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{cleartextNotesUrl}}"}""")
            .AddResponse(cleartextNotesUrl, notesContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(ApiKeyOf(handler, cleartextNotesUrl)).IsNull();
        await Assert.That(AuthorizationOf(handler, cleartextNotesUrl)).IsNull();
        await Assert.That(result?.Text).IsEqualTo(notesContent);
    }

    [Test]
    public async Task GetReleaseNotesAsync_UnparsableServiceIndexUrl_SendsNoCredentialAnywhere()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{ChangelogUrl}}"}""")
            .AddResponse(ChangelogUrl, ChangelogContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            "not a parsable service index url", "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(ApiKeyOf(handler, LeafUrl)).IsNull();
        await Assert.That(AuthorizationOf(handler, LeafUrl)).IsNull();
        await Assert.That(ApiKeyOf(handler, CatalogEntryUrl)).IsNull();
        await Assert.That(result?.Text).IsEqualTo(ChangelogContent);
    }

    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesOnForeignHttpsHost_SendsNoCredentialButReturnsContent()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{ChangelogUrl}}"}""")
            .AddResponse(ChangelogUrl, ChangelogContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(ApiKeyOf(handler, ChangelogUrl)).IsNull();
        await Assert.That(AuthorizationOf(handler, ChangelogUrl)).IsNull();
        await Assert.That(result?.Text).IsEqualTo(ChangelogContent);
    }

    [Test]
    [Arguments("http://169.254.169.254/latest/meta-data/iam/security-credentials/")]
    [Arguments("http://127.0.0.1:8080/admin")]
    [Arguments("https://changelog.example.com/notes.md")]
    public async Task GetReleaseNotesAsync_OffOriginReleaseNotes_IsFetchedOnTheScreenedClient(
        string releaseNotesUrl)
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{releaseNotesUrl}}"}""")
            .AddResponse(releaseNotesUrl, "NOTES");
        var provider = CreateProvider(handler, out var factory);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        var urls = handler.RequestLog.Select(r => r.Url).ToList();
        await Assert.That(factory.NameForRequestTo(urls, releaseNotesUrl))
            .IsEqualTo(NuGetFeed.PublicFetchHttpClientName).Because("the feed chooses this URL and its body reaches the report, so it could read the cloud metadata endpoint if it went on the feed client");
    }

    [Test]
    public async Task GetReleaseNotesAsync_SameOriginReleaseNotes_StaysOnTheCredentialedClient()
    {
        const string sameOriginNotes = "https://api.nuget.org/v3/notes/testpkg.md";
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{sameOriginNotes}}"}""")
            .AddResponse(sameOriginNotes, "PRIVATE NOTES");
        var provider = CreateProvider(handler, out var factory);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        var urls = handler.RequestLog.Select(r => r.Url).ToList();
        await Assert.That(result?.Text).IsEqualTo("PRIVATE NOTES");
        await Assert.That(factory.NameForRequestTo(urls, sameOriginNotes))
            .IsEqualTo(NuGetFeed.HttpClientName);
        await Assert.That(ApiKeyOf(handler, sameOriginNotes)).IsEqualTo(ApiKey).Because("an on-premises feed lives on a private address, and its own releaseNotes URL must keep working");
    }

    [Test]
    public async Task GetReleaseNotesAsync_OffOriginCatalogEntry_IsFetchedOnTheScreenedClient()
    {
        const string foreignCatalogEntry = "http://169.254.169.254/latest/meta-data/";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(LeafUrl, $$"""{"catalogEntry":"{{foreignCatalogEntry}}"}""")
            .AddResponse(foreignCatalogEntry, """{"releaseNotes":"INTERNAL SECRET"}""");
        var provider = CreateProvider(handler, out var factory);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        var urls = handler.RequestLog.Select(r => r.Url).ToList();
        await Assert.That(factory.NameForRequestTo(urls, foreignCatalogEntry))
            .IsEqualTo(NuGetFeed.PublicFetchHttpClientName);
        await Assert.That(ApiKeyOf(handler, foreignCatalogEntry)).IsNull();
    }

    [Test]
    public async Task GetReleaseNotesAsync_ScreenedClientRefusesTheHost_ReturnsNullAndDoesNotPassOnTheLink()
    {
        const string blockedUrl = "http://metadata.internal/latest";
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{blockedUrl}}"}""")
            .ThrowFor(blockedUrl, new PublicAddressBlockedException("metadata.internal"));
        var provider = CreateProvider(handler);
        var gaps = ReadGaps.Track();

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(gaps.UnreadNotesPage).IsEmpty().Because("a report would send its reader to an address ody refused");
    }

    private static string? ApiKeyOf(FakeCatalogHttpHandler handler, string url) =>
        RequestTo(handler, url).ApiKey;

    private static string? AuthorizationOf(FakeCatalogHttpHandler handler, string url) =>
        RequestTo(handler, url).Authorization?.ToString();
}
