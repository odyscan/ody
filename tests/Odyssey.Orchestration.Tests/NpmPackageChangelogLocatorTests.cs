using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class NpmPackageChangelogLocatorTests
{
    private const string Listing = "https://data.jsdelivr.com/v1/packages/npm/rxjs@7.8.2?structure=flat";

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
    public async Task FindAsync_ListingFails_Throws()
    {
        _handler.AddResponse(Listing, HttpStatusCode.InternalServerError, string.Empty);

        await Assert.That(() => Find("rxjs", "7.8.2")).Throws<HttpRequestException>();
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

    private Task<string?> Find(string name, string version, string registry = "https://registry.npmjs.org/") =>
        new NpmPackageChangelogLocator(new SingleClientHttpClientFactory(new HttpClient(_handler)))
            .FindAsync(new SourceDescriptor(ScanSourceType.Npm, registry, AuthCredential.None, name), version, CancellationToken.None);

    private static string FilesJson(params string[] names) =>
        $$"""{"type":"npm","name":"rxjs","version":"7.8.2","files":[{{string.Join(',', names.Select(n => $$"""{"name":"{{n}}","size":1}"""))}}]}""";
}
