using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class NpmPackageChangelogLocatorTests
{
    private const string Listing = "https://data.jsdelivr.com/v1/packages/npm/rxjs@7.8.2?structure=flat";

    private static readonly DateTimeOffset Now = new(2026, 10, 2, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeHttpMessageHandler _handler = new();

    [Test]
    public async Task FindAsync_PackageShippingAChangelog_GivesItsFileAtThatVersion()
    {
        _handler.AddResponse(Listing, FilesJson("/package.json", "/CHANGELOG.md", "/dist/cjs/index.js"));

        var url = await Find("rxjs", "7.8.2");

        await Assert.That(url).IsEqualTo("https://cdn.jsdelivr.net/npm/rxjs@7.8.2/CHANGELOG.md");
        await Assert.That(_handler.SentRequests).HasSingleItem()
            .Because("one listing finds the file, however many names a changelog may have");
    }

    [Test]
    public async Task FindAsync_ScopedPackage_KeepsTheScopeInThePath()
    {
        _handler.AddResponse(
            "https://data.jsdelivr.com/v1/packages/npm/@angular/core@17.0.0?structure=flat", FilesJson("/CHANGELOG.md"));

        var url = await Find("@angular/core", "17.0.0");

        await Assert.That(url).IsEqualTo("https://cdn.jsdelivr.net/npm/@angular/core@17.0.0/CHANGELOG.md");
    }

    [Test]
    public async Task FindAsync_PackageWithAnotherChangelogName_FindsIt()
    {
        _handler.AddResponse(Listing, FilesJson("/README.md", "/History.md"));

        var url = await Find("rxjs", "7.8.2");

        await Assert.That(url).IsEqualTo("https://cdn.jsdelivr.net/npm/rxjs@7.8.2/History.md");
    }

    [Test]
    public async Task FindAsync_ChangelogOnlyInAFolder_FindsNone()
    {
        _handler.AddResponse(Listing, FilesJson("/node_modules/dep/CHANGELOG.md", "/docs/CHANGELOG.md"));

        await Assert.That(await Find("rxjs", "7.8.2")).IsNull()
            .Because("a file in a folder can belong to another package");
    }

    [Test]
    public async Task FindAsync_VersionJsDelivrDoesNotHave_FindsNone()
    {
        await Assert.That(await Find("rxjs", "7.8.2")).IsNull();
    }

    [Test]
    public async Task FindAsync_ChangelogNameInAnotherCase_GivesTheFileAsListed()
    {
        _handler.AddResponse(Listing, FilesJson("/ChangeLog.md"));

        var url = await Find("rxjs", "7.8.2");

        await Assert.That(url).IsEqualTo("https://cdn.jsdelivr.net/npm/rxjs@7.8.2/ChangeLog.md");
    }

    [Test]
    public async Task FindAsync_ListingWithEntriesOfAnotherShape_SkipsThem()
    {
        _handler.AddResponse(Listing, """{"files":[{"name":5},{"size":1},"x",{"name":"/CHANGELOG.md"}]}""");

        var url = await Find("rxjs", "7.8.2");

        await Assert.That(url).IsEqualTo("https://cdn.jsdelivr.net/npm/rxjs@7.8.2/CHANGELOG.md");
    }

    [Test]
    [Arguments("""{"files":"x"}""")]
    [Arguments("""[]""")]
    public async Task FindAsync_ListingWithNoFileList_FindsNone(string listing)
    {
        _handler.AddResponse(Listing, listing);

        await Assert.That(await Find("rxjs", "7.8.2")).IsNull();
    }

    [Test]
    public async Task FindAsync_ListingOverTheSizeLimit_FindsNone()
    {
        _handler.AddResponse(Listing, new string(' ', NpmPackageChangelogLocator.MaxListingBytes + 1));
        var bounded = new BoundedResponseHandler(NullLogger<BoundedResponseHandler>.Instance, int.MaxValue) { InnerHandler = _handler };

        var url = await Find("rxjs", "7.8.2", handler: bounded);

        await Assert.That(url).IsNull();
    }

    [Test]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.Gone)]
    public async Task FindAsync_PackageJsDelivrWillNotServe_FindsNone(HttpStatusCode status)
    {
        _handler.AddResponse(Listing, status, string.Empty);

        await Assert.That(await Find("rxjs", "7.8.2")).IsNull()
            .Because("jsDelivr refuses packages over its size limit, and that is no outage");
    }

    [Test]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    public async Task FindAsync_ListingFails_ThrowsATransientFailure(HttpStatusCode status)
    {
        _handler.AddResponse(Listing, status, string.Empty);

        await Assert.That(() => Find("rxjs", "7.8.2")).Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task FindAsync_ListingStatesAWait_PassesItOn()
    {
        _handler.AddResponse(
            Listing, HttpStatusCode.TooManyRequests, string.Empty, new Dictionary<string, string> { ["Retry-After"] = "120" });

        var failure = await Assert.That(() => Find("rxjs", "7.8.2")).Throws<TransientHttpRequestException>();

        await Assert.That(failure!.RetryAfter).IsEqualTo(Now.AddSeconds(120));
    }

    [Test]
    public async Task FindAsync_ListingGetsNoAnswer_ThrowsATransientFailure()
    {
        _handler.ThrowFor(Listing, new HttpRequestException("connection reset"));

        await Assert.That(() => Find("rxjs", "7.8.2")).Throws<TransientHttpRequestException>();
    }

    [Test]
    [Arguments("https://npm.example.com/")]
    [Arguments("https://registry.npmjs.org.example.com")]
    public async Task FindAsync_PackageFromAnotherRegistry_AsksNothing(string registry)
    {
        await Assert.That(await Find("rxjs", "7.8.2", registry)).IsNull()
            .Because("jsDelivr serves public npm, where a private package's name may belong to someone else");
        await Assert.That(_handler.SentRequests).IsEmpty();
    }

    [Test]
    [Arguments("../evil", "1.0.0")]
    [Arguments("rxjs?x=1", "1.0.0")]
    [Arguments("rxjs", "1.0.0/../../x")]
    [Arguments("rxjs", "1.0.0?x")]
    public async Task FindAsync_NameOrVersionThatIsNotAPathSegment_AsksNothing(string name, string version)
    {
        await Assert.That(await Find(name, version)).IsNull();
        await Assert.That(_handler.SentRequests).IsEmpty();
    }

    private Task<string?> Find(
        string name, string version, string registry = "https://registry.npmjs.org/", HttpMessageHandler? handler = null) =>
        new NpmPackageChangelogLocator(new SingleClientHttpClientFactory(new HttpClient(handler ?? _handler)), new FakeTimeProvider(Now))
            .FindAsync(new SourceDescriptor(ScanSourceType.Npm, registry, AuthCredential.None, name), version, CancellationToken.None);

    private static string FilesJson(params string[] names) =>
        $$"""{"type":"npm","name":"rxjs","version":"7.8.2","files":[{{string.Join(',', names.Select(n => $$"""{"name":"{{n}}","size":1}"""))}}]}""";
}
