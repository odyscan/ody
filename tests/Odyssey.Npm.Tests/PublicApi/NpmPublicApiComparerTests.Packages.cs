using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner;
using Odyssey.Tests.Common;
using static Odyssey.Npm.PublicApi.Tests.TestTarball;

namespace Odyssey.Npm.PublicApi.Tests;

/// <summary>Which files of the two packages are public, and what happens when they can't be compared.</summary>
public sealed partial class NpmPublicApiComparerTests
{
    private const string One = "export declare const kept: 1; export declare const gone: 1;";
    private const string Two = "export declare const kept: 1;";
    private const string Unreadable = "the package file of 2.0.0 could not be read";

    [Test]
    public async Task CompareAsync_NoExportsMap_ComparesTheMainFileAndTheTopFolder()
    {
        var before = Of(
            ("package.json", "{}"), ("index.d.ts", Two),
            ("link.d.ts", One), ("link.js", ""),
            ("amp.d.ts", One), ("amp.js", ""),
            ("onlyjs.d.ts", One), ("onlyjs.js", ""),
            ("helpers.d.ts", One),
            ("dist/deep.d.ts", One), ("dist/deep.js", ""));
        var after = Of(("package.json", "{}"), ("index.d.ts", Two), ("link.d.ts", Two), ("onlyjs.js", ""));

        var found = await CompareAsync(before, after);

        await Assert.That(Lines(found)).IsEquivalentTo(["test/amp: all (amp.d.ts)", "test/link: gone (link.d.ts)"])
            .Because("a file that lost only its types can still be imported, and helpers.d.ts never could be");
        await Assert.That(found.Removed.All(r => r.IsImportPath)).IsTrue();
    }

    [Test]
    [Arguments("""{"exports":{".":{"types":"./a.d.ts","default":"./a.js"}}}""")]
    [Arguments("""{"exports":{".":{"import":{"types":"./a.d.ts"},"require":{"types":"./missing.d.cts"}}}}""")]
    [Arguments("""{"exports":{".":"./a.js"}}""")]
    [Arguments("""{"exports":{".":{"types@<=5.0":"./none.d.ts","types":"./a.d.ts"}}}""")]
    [Arguments("""{"exports":["./missing.js","./a.js"]}""")]
    [Arguments("""{"exports":"./a.js","types":"./missing.d.ts"}""")]
    [Arguments("""{"typings":"a"}""")]
    [Arguments("""{"exports":{".":"./missing.js"},"types":"a.d.ts"}""")]
    [Arguments("""{"exports":{".":{"require":"./none.js","import":"./a.js"}}}""")]
    [Arguments("""{"main":"./a.js"}""")]
    [Arguments("""{"main":"lib","types":7}""")]
    public async Task CompareAsync_MainFile_IsFoundAsTypeScriptFindsIt(string manifest)
    {
        var name = manifest.Contains("lib", StringComparison.Ordinal) ? "lib/index.d.ts" : "a.d.ts";

        await Assert.That(Lines(await CompareAsync(Of(("package.json", manifest), (name, One), ("none.d.ts", Two)), Types(Two))))
            .IsEquivalentTo([$"test: gone ({name})"]);
    }

    [Test]
    public async Task CompareAsync_GoneFromSeveralPaths_IsListedOnceUnderTheShortest()
    {
        const string manifest = """{"exports":{"./longer":"./a.js",".":"./index.js","./removed":"./a.js"}}""";
        const string smaller = """{"exports":{"./longer":"./a.js",".":"./index.js"}}""";

        var found = await CompareAsync(
            Of(("package.json", manifest), ("a.d.ts", One), ("index.d.ts", "export * from './a';")),
            Of(("package.json", smaller), ("a.d.ts", Two), ("index.d.ts", "export * from './a';")));

        await Assert.That(Lines(found)).IsEquivalentTo(["test: gone (index.d.ts)"])
            .Because("a path removed from an exports map is already reported from the registry's metadata");
    }

    [Test]
    public async Task CompareAsync_TypesPackage_NamesThePackageItDescribes()
    {
        var before = Of(("package.json", """{"types":"index.d.ts"}"""), ("index.d.ts", $"/// <reference path=\"fs.d.ts\" />\nexport {{}};"), ("fs.d.ts", $"declare module 'fs' {{ {One} }}"));
        var after = Of(("package.json", """{"types":"index.d.ts"}"""), ("index.d.ts", $"/// <reference path=\"fs.d.ts\" />\nexport {{}};"), ("fs.d.ts", $"declare module 'fs' {{ {Two} }}"));

        await Assert.That(Lines(await CompareAsync(before, after, "@types/babel__core"))).IsEquivalentTo(["fs: gone (fs.d.ts)"]);
        await Assert.That(Lines(await CompareAsync(Types(One), Types(Two), "@types/babel__core"))).IsEquivalentTo(["@babel/core: gone (index.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_TypesOnOneSideOnly_SaysWhyOrHasNothingToCompare()
    {
        var untyped = Of(("package.json", "{}"), ("index.js", ""));

        await Assert.That(await CompareAsync(untyped, Types(One))).IsEqualTo(PublicApiComparison.None);
        await Assert.That((await CompareAsync(Types(One), untyped)).NotCompared).IsEqualTo("the new version has no type definitions");
    }

    [Test]
    public async Task CompareAsync_MainFileMoved_ReportsTheImportPathOfTheOldOne()
    {
        var before = Of(("package.json", """{"main":"a.js"}"""), ("a.d.ts", Two), ("a.js", ""));
        var after = Of(("package.json", """{"main":"b.js"}"""), ("b.d.ts", Two), ("b.js", ""));

        await Assert.That(Lines(await CompareAsync(before, after))).IsEquivalentTo(["test/a: all (a.d.ts)"]);
    }

    [Test]
    public async Task CompareAsync_OldVersionHasNoTypes_DoesNotDownloadTheNewOne()
    {
        List<string> asked = [];

        await AskAsync(version =>
        {
            asked.Add(version);
            return Answer(Of(("package.json", "{}")));
        });

        await Assert.That(asked).IsEquivalentTo(["1.0.0"]);
    }

    [Test]
    public async Task CompareAsync_DownloadTimesOut_IsNotTriedAgain()
    {
        List<string> asked = [];

        await Assert.That(async () =>
        {
            await AskAsync(
                version =>
                {
                    asked.Add(version);
                    throw new TaskCanceledException("Simulated timeout.");
                },
                retries: 3);
        }).Throws<TaskCanceledException>();

        await Assert.That(asked).HasSingleItem().Because("each try may take minutes, and only two packages are compared at once");
    }

    [Test]
    public async Task CompareAsync_Cancelled_Stops()
    {
        using var cancellation = new CancellationTokenSource();

        await Assert.That(async () =>
        {
            await AskAsync(
                _ =>
                {
                    cancellation.Cancel();
                    return Answer(Types(One));
                },
                cancellationToken: cancellation.Token);
        }).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task CompareAsync_PackageTooBig_SaysWhichVersion()
    {
        var found = await AskAsync(_ => throw new ResponseTooLargeException("https://registry.example/", 1, 2));

        await Assert.That(found!.NotCompared).IsEqualTo("the package file of 1.0.0 is over 100 MB");
        await Assert.That(found.MayRetry).IsFalse();
    }

    [Test]
    public async Task CompareAsync_NotAPackage_Throws()
    {
        await Assert.That(async () => { await CompareAsync(Types(One), "<html>Sign in</html>"u8.ToArray()); }).Throws<HttpRequestException>()
            .Because("a proxy's page is a failed download, which a later scan may get right");
    }

    [Test]
    public async Task CompareAsync_VersionNotOnTheRegistry_GivesNull()
    {
        await Assert.That(await AskAsync(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).IsNull();
    }

    [Test]
    [Arguments("https://registry.example/files", true)]
    [Arguments("https://cdn.example/files", false)]
    public async Task CompareAsync_PackageOnAnotherHost_GetsNoCredential(string files, bool isSent)
    {
        var sent = new List<(string Path, AuthenticationHeaderValue? Credential)>();

        await AskAsync(_ => Answer(Types(One)), files: files, sent: sent);

        var downloads = sent.Where(r => r.Path.EndsWith(".tgz", StringComparison.Ordinal)).ToList();
        await Assert.That(downloads.Count).IsEqualTo(2);
        await Assert.That(downloads.All(r => r.Credential is not null == isSent)).IsTrue();
    }

    [Test]
    [Arguments("ftp://registry.example/files")]
    [Arguments("files")]
    public async Task CompareAsync_PackageUrlIsNotHttp_GivesNull(string files)
    {
        await Assert.That(await AskAsync(_ => Answer(Types(One)), files: files)).IsNull();
    }

    private static async Task<PublicApiComparison> CompareAsync(byte[] before, byte[] after, string package = "test") =>
        (await AskAsync(version => Answer(version == "1.0.0" ? before : after), package))!;

    private static HttpResponseMessage Answer(byte[] file) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(file) };

    private static Task<PublicApiComparison?> AskAsync(
        Func<string, HttpResponseMessage> download,
        string package = "test",
        string files = "https://registry.example/files",
        List<(string Path, AuthenticationHeaderValue? Credential)>? sent = null,
        int retries = 0,
        CancellationToken cancellationToken = default)
    {
        var handler = new StubHandler(request =>
        {
            var url = request.RequestUri!.AbsoluteUri;
            sent?.Add((url, request.Headers.Authorization));
            var version = url.Contains("1.0.0", StringComparison.Ordinal) ? "1.0.0" : "2.0.0";
            return url.EndsWith(".tgz", StringComparison.Ordinal)
                ? download(version)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"version":"{{version}}","dist":{"tarball":"{{files}}/{{version}}.tgz"} }"""),
                };
        });
        var options = Options.Create(new NpmScannerOptions { MaxRetryAttempts = retries, RetryDelayBaseMs = 0 });
        var registry = new NpmRegistryClient(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, options);
        var comparer = new NpmPublicApiComparer(
            registry, new NpmPackageDownloader(new SingleClientHttpClientFactory(new HttpClient(handler)), options, NullLogger<NpmPackageDownloader>.Instance),
            NullLogger<NpmPublicApiComparer>.Instance);
        return comparer.CompareAsync(
            new SourceDescriptor(ScanSourceType.Npm, "https://registry.example/", new AuthCredential("secret", CredentialScheme.BearerToken), package),
            "1.0.0", "2.0.0", cancellationToken);
    }
}
