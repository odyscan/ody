using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed partial class NuGetReleaseNotesProviderTests
{
    private const string ServiceIndexUrl = "https://api.nuget.org/v3/index.json";
    private const string RegistrationsBaseUrl = "https://api.nuget.org/v3/registrations2-semver2/";
    private const string LeafUrl = "https://api.nuget.org/v3/registrations2-semver2/testpkg/1.0.0.json";
    private const string CatalogEntryUrl = "https://api.nuget.org/v3/catalog0/data/2024.01.01/testpkg.1.0.0.json";
    private const string ChangelogUrl = "https://raw.githubusercontent.com/owner/repo/main/CHANGELOG.md";
    private const string ChangelogContent = "## v1.0.0\n- Initial release";

    private const string ApiKey = "super-secret-api-key";
    private const string BearerToken = "super-secret-bearer-token";
    private static readonly AuthCredential ApiKeyCredential = new(ApiKey, CredentialScheme.ApiKey);
    private static readonly AuthCredential BearerCredential = new(BearerToken, CredentialScheme.BearerToken);

    private static NuGetReleaseNotesProvider CreateProvider(
        FakeCatalogHttpHandler handler, CapturingLogger<NuGetReleaseNotesProvider>? logger = null) =>
        CreateProvider(handler, out _, logger);

    private static NuGetReleaseNotesProvider CreateProvider(
        FakeCatalogHttpHandler handler,
        out SingleClientHttpClientFactory factory,
        CapturingLogger<NuGetReleaseNotesProvider>? logger = null,
        ILinkedNotesReader? linkedNotes = null,
        Func<string>? listedCatalogEntryUrl = null)
    {
        factory = new SingleClientHttpClientFactory(new HttpClient(handler));
        var serviceIndex = new FakeServiceIndex(
            new FakeRegistrationClient([], listedCatalogEntryUrl), registrationsBaseUrl: RegistrationsBaseUrl);
        return new NuGetReleaseNotesProvider(
            factory,
            serviceIndex,
            linkedNotes ?? new FakeLinkedNotesReader(),
            logger ?? new CapturingLogger<NuGetReleaseNotesProvider>());
    }

    private static FakeCatalogHttpHandler CatalogHandlerReturning(string catalogEntryJson) =>
        new FakeCatalogHttpHandler()
            .AddResponse(LeafUrl, $$"""{"catalogEntry":"{{CatalogEntryUrl}}"}""")
            .AddResponse(CatalogEntryUrl, catalogEntryJson);

    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesIsUrl_FetchesUrlAndReturnsContent()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{ChangelogUrl}}"}""")
            .AddResponse(ChangelogUrl, ChangelogContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(ChangelogContent);
    }

    [Test]
    public async Task GetReleaseNotesAsync_VersionListNamesTheCatalogEntry_ReadsOnlyThatEntry()
    {
        var handler = new FakeCatalogHttpHandler().AddResponse(CatalogEntryUrl, """{"releaseNotes":"Fixes"}""");
        var provider = CreateProvider(handler, out _, listedCatalogEntryUrl: () => CatalogEntryUrl);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Fixes");
        await Assert.That(handler.RequestLog.Select(r => r.Url)).IsEquivalentTo([CatalogEntryUrl]);
    }

    [Test]
    public async Task GetReleaseNotesAsync_VersionListCannotBeRead_ReadsTheVersionsOwnDocument()
    {
        var handler = CatalogHandlerReturning("""{"releaseNotes":"Fixes"}""");
        var provider = CreateProvider(handler, out _, listedCatalogEntryUrl: () => throw new HttpRequestException("500"));

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Fixes");
    }

    /// <summary>
    /// Only the notes fetch, whose URL the package author chooses, tightens the client's 10 MiB cap to 4 MiB.
    /// </summary>
    [Test]
    public async Task GetReleaseNotesAsync_TightensTheCapOnTheAuthorChosenUrlOnly()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{ChangelogUrl}}"}""")
            .AddResponse(ChangelogUrl, ChangelogContent);

        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.MaxResponseBytesByUrl[ChangelogUrl])
            .IsEqualTo(NuGetReleaseNotesProvider.MaxReleaseNotesBytes);
        await Assert.That(handler.MaxResponseBytesByUrl[LeafUrl]).IsNull();
        await Assert.That(handler.MaxResponseBytesByUrl[CatalogEntryUrl]).IsNull();
    }

    /// <summary>
    /// A <c>releaseNotes</c> value is often the GitHub page for the file, which wraps it in the site's HTML.
    /// </summary>
    [Test]
    [Arguments("https://github.com/owner/repo/blob/v1.0.0/docs/CHANGELOG.md", "https://raw.githubusercontent.com/owner/repo/v1.0.0/docs/CHANGELOG.md")]
    [Arguments("https://github.com/owner/repo/raw/main/CHANGELOG.md", "https://raw.githubusercontent.com/owner/repo/main/CHANGELOG.md")]
    [Arguments("https://github.com/owner/repo/releases/download/v1.0.0/notes.md", "https://github.com/owner/repo/releases/download/v1.0.0/notes.md")]
    public async Task GetReleaseNotesAsync_ReleaseNotesIsGitHubFileUrl_FetchesTheFileItself(string notesUrl, string fileUrl)
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{notesUrl}}"}""")
            .AddResponse(fileUrl, ChangelogContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(ChangelogContent);
        await Assert.That(handler.RequestLog.Select(r => r.Url)).Contains(fileUrl);
        await Assert.That(handler.RequestLog.Select(r => r.Url)).DoesNotContain(u => u.Contains("/blob/") || u.Contains("/raw/"));
    }

    /// <summary>
    /// Fetched notes carry the URL the author wrote, without any credential, since it reaches the report.
    /// Inline notes carry none.
    /// </summary>
    [Test]
    [Arguments(
        "https://github.com/owner/repo/blob/v1.0.0/docs/CHANGELOG.md",
        "https://raw.githubusercontent.com/owner/repo/v1.0.0/docs/CHANGELOG.md",
        "https://github.com/owner/repo/blob/v1.0.0/docs/CHANGELOG.md")]
    [Arguments(
        "https://user:hunter2@example.com/notes.md?token=abc",
        "example.com/notes.md",
        "https://example.com/notes.md?token=REDACTED")]
    public async Task GetReleaseNotesAsync_ReleaseNotesIsAUrl_CarriesItCredentialSafe(
        string notesUrl, string fetchedFrom, string expectedUrl)
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{notesUrl}}"}""")
            .AddResponse(fetchedFrom, ChangelogContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Url).IsEqualTo(expectedUrl);
    }

    /// <summary>A GitHub page that is not a file is left to the GitHub Releases enricher. The skip is logged.</summary>
    [Test]
    [Arguments("https://github.com/owner/repo/releases")]
    [Arguments("https://github.com/owner/repo/releases/tag/v1.0.0")]
    [Arguments("https://github.com/owner/repo/tree/main/release-notes")]
    public async Task GetReleaseNotesAsync_ReleaseNotesIsAGitHubPage_ReturnsNullWithoutFetching(string pageUrl)
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{pageUrl}}"}""");
        var logger = new CapturingLogger<NuGetReleaseNotesProvider>();

        var provider = CreateProvider(handler, logger);
        var gaps = ReadGaps.Track();

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(gaps.UnreadNotesPage).IsEqualTo(pageUrl);
        await Assert.That(handler.RequestLog.Select(r => r.Url)).DoesNotContain(pageUrl);
        await Assert.That(logger.Messages(LogLevel.Information)).Contains(m => m.Contains(pageUrl) && m.Contains("GitHub page"));
    }

    [Test]
    public async Task GetReleaseNotesAsync_GitHubBlobPageRawFileNotFound_ReturnsNull()
    {
        var handler = CatalogHandlerReturning(
            """{"releaseNotes":"https://github.com/owner/repo/blob/main/CHANGELOG.md"}""");

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    /// <summary>Whether the page declares itself as HTML or only looks like it.</summary>
    [Test]
    [Arguments("\n  <!DOCTYPE html>\n<html lang=\"en\"><body>nav nav nav</body></html>", "text/plain")]
    [Arguments("<HTML><body>nav</body></HTML>", "text/plain")]
    [Arguments("<div>a fragment the sniff would pass</div>", "text/html")]
    public async Task GetReleaseNotesAsync_ReleaseNotesUrlAnswersWithHtml_ReturnsNullAndWarns(string body, string mediaType)
    {
        const string notesUrl = "https://example.com/notes";
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{notesUrl}}"}""")
            .AddResponse(notesUrl, body, mediaType);
        var logger = new CapturingLogger<NuGetReleaseNotesProvider>();

        var provider = CreateProvider(handler, logger);
        var gaps = ReadGaps.Track();

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(gaps.UnreadNotesPage).IsEqualTo(notesUrl);
        await Assert.That(gaps.Any).IsFalse().Because("the page answered, so asking again tells nothing new");
        await Assert.That(logger.Warnings).Contains(m => m.Contains(notesUrl) && m.Contains("HTML page"));
    }

    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesUrlAnswersWithHtml_WarningRedactsTheUrl()
    {
        const string notesUrl = "https://user:hunter2@example.com/notes?token=abc";
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{notesUrl}}"}""")
            .AddResponse("example.com/notes", "<html>", "text/html");
        var logger = new CapturingLogger<NuGetReleaseNotesProvider>();

        var provider = CreateProvider(handler, logger);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(logger.Warnings).Contains(m => m.Contains("example.com/notes"));
        await Assert.That(logger.Warnings).DoesNotContain(m => m.Contains("hunter2") || m.Contains("abc"));
    }

    [Test]
    [Arguments("Bug fixes and performance improvements")]
    [Arguments("http://")]
    [Arguments("ftp://example.com/CHANGELOG.md")]
    public async Task GetReleaseNotesAsync_ReleaseNotesIsInlineText_ReturnsTextDirectly(string inlineNotes)
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{inlineNotes}}"}""");

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(inlineNotes);
        await Assert.That(result?.Url).IsEmpty();
    }

    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesIsNull_ReturnsNull()
    {
        var handler = CatalogHandlerReturning("""{"releaseNotes":null}""");

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    /// <summary>The common shape, and a different path through the JSON reader than an explicit <c>null</c>.</summary>
    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesPropertyAbsent_ReturnsNull()
    {
        var handler = CatalogHandlerReturning("""{"id":"testpkg"}""");

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound, false)]
    [Arguments(HttpStatusCode.TooManyRequests, true)]
    [Arguments(HttpStatusCode.ServiceUnavailable, true)]
    public async Task GetReleaseNotesAsync_CatalogEntryFetchFails_ReturnsNull(HttpStatusCode status, bool mayAnswerLater)
    {
        var gaps = ReadGaps.Track();
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(LeafUrl, $$"""{"catalogEntry":"{{CatalogEntryUrl}}"}""")
            .AddStatus(CatalogEntryUrl, status);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(gaps.Any).IsEqualTo(mayAnswerLater);
    }

    /// <summary>A dead link from the package author is ordinary: the version is still reported.</summary>
    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesUrlNotFound_ReturnsNull()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{ChangelogUrl}}"}""");

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetReleaseNotesAsync_RegistrationLeafNotFound_ReturnsNull()
    {
        var handler = new FakeCatalogHttpHandler();

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "99.99.99", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetReleaseNotesAsync_ReleaseNotesUrlWithLeadingWhitespace_TrimsThenFetchesUrl()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"  {{ChangelogUrl}}  "}""")
            .AddResponse(ChangelogUrl, ChangelogContent);

        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(ChangelogContent);
    }

    [Test]
    public async Task GetReleaseNotesAsync_TraversalPackageId_RequestStaysUnderRegistrationsPath()
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "../../etc/passwd", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url).IsEqualTo(
            "https://api.nuget.org/v3/registrations2-semver2/..%2F..%2Fetc%2Fpasswd/1.0.0.json");
    }

    [Test]
    public async Task GetReleaseNotesAsync_TraversalVersion_RequestStaysUnderRegistrationsPath()
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "../../../evil", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url).IsEqualTo(
            "https://api.nuget.org/v3/registrations2-semver2/testpkg/..%2F..%2F..%2Fevil.json");
    }

    [Test]
    [Arguments("testpkg?x=1", "https://api.nuget.org/v3/registrations2-semver2/testpkg%3Fx%3D1/1.0.0.json")]
    [Arguments("testpkg#frag", "https://api.nuget.org/v3/registrations2-semver2/testpkg%23frag/1.0.0.json")]
    public async Task GetReleaseNotesAsync_PackageIdWithUrlDelimiter_KeepsItInThePathSegment(
        string packageId, string expectedUrl)
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, packageId, "1.0.0", AuthCredential.None, CancellationToken.None);

        var requested = handler.RequestLog.Single().Url;

        await Assert.That(requested).IsEqualTo(expectedUrl);
        await Assert.That(new Uri(requested).Query).IsEmpty();
        await Assert.That(new Uri(requested).Fragment).IsEmpty();
    }

    [Test]
    [Arguments("testpkg?x=1")]
    [Arguments("testpkg#frag")]
    public async Task GetReleaseNotesAsync_VersionWithUrlDelimiter_KeepsItInThePathSegment(string version)
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", version, AuthCredential.None, CancellationToken.None);

        var requested = new Uri(handler.RequestLog.Single().Url);

        await Assert.That(requested.Query).IsEmpty();
        await Assert.That(requested.Fragment).IsEmpty();
        await Assert.That(requested.Segments.Length).IsEqualTo(5);
    }

    [Test]
    public async Task GetReleaseNotesAsync_DottedPackageId_IsLowercasedButNotEscaped()
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "Microsoft.Extensions.Logging", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url).IsEqualTo(
            "https://api.nuget.org/v3/registrations2-semver2/microsoft.extensions.logging/1.0.0.json").Because("\".\" is unreserved in a URL, so it stays as is");
    }

    [Test]
    [Arguments("1.0.0-beta.1", "1.0.0-beta.1")]
    [Arguments("1.0.0+build", "1.0.0%2Bbuild")]
    [Arguments("1.0.0-beta.1+build.5", "1.0.0-beta.1%2Bbuild.5")]
    public async Task GetReleaseNotesAsync_VersionShape_IsEncodedForTheWire(
        string version, string expectedSegment)
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", version, AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url).IsEqualTo(
            $"https://api.nuget.org/v3/registrations2-semver2/testpkg/{expectedSegment}.json").Because("build metadata's + goes as %2B; api.nuget.org decodes the segment before matching");
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task GetReleaseNotesAsync_RelativeSegmentPackageId_ReturnsNullAndSendsNoRequest(
        string packageId)
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, packageId, "1.0.0", ApiKeyCredential, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.RequestLog).IsEmpty().Because("\".\" and \"..\" cannot be made safe by encoding, and a throw would fail the scan over one manifest entry");
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task GetReleaseNotesAsync_RelativeSegmentVersion_ReturnsNullAndSendsNoRequest(string version)
    {
        var handler = new FakeCatalogHttpHandler();
        var provider = CreateProvider(handler);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", version, ApiKeyCredential, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.RequestLog).IsEmpty();
    }

    [Test]
    public async Task GetReleaseNotesAsync_NotesOverTheCap_ReturnsNullAndWarns()
    {
        var handler = CatalogHandlerReturning($$"""{"releaseNotes":"{{ChangelogUrl}}"}""")
            .ThrowFor(ChangelogUrl, new ResponseTooLargeException(
                ChangelogUrl, NuGetReleaseNotesProvider.MaxReleaseNotesBytes, NuGetReleaseNotesProvider.MaxReleaseNotesBytes + 1L));
        var logger = new CapturingLogger<NuGetReleaseNotesProvider>();
        var provider = CreateProvider(handler, logger);

        var result = await provider.GetReleaseNotesAsync(
            ServiceIndexUrl, "testpkg", "1.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(logger.Warnings).HasSingleItem().Because("the cap itself is the bounded client job; this is what the provider does when it refuses");
    }

    private static (string Url, AuthenticationHeaderValue? Authorization, string? ApiKey)
        RequestTo(FakeCatalogHttpHandler handler, string url) =>
        handler.RequestLog.Single(r => r.Url == url);
}
