using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

/// <summary>A repository the package moved to is a source only from the version that first names it.</summary>
public sealed class NuGetSourceStartTests
{
    private const string FeedUrl = "https://api.nuget.org/v3/index.json";
    private const string LeafPrefix = "https://api.nuget.org/v3/catalog0/data/pkg.";
    private const string PagePrefix = "https://api.nuget.org/v3/registration5/package/page/";
    private const string GrpcUrl = "https://github.com/grpc/grpc";
    private const string GrpcDotnetUrl = "https://github.com/grpc/grpc-dotnet";
    private const string SiteUrl = "https://lib.example/";

    [Test]
    public async Task DiscoverAsync_AnOlderVersionNamesAnotherRepository_TheRepositoryStartsJustAboveIt()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("2.46.5", GrpcUrl), ("2.46.6", GrpcUrl),
            ("2.47.0-pre1", GrpcDotnetUrl), ("2.47.0", GrpcDotnetUrl), ("2.48.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.Count).IsEqualTo(2);
        await Assert.That(hint.Candidates.All(c => c.Start == new SourceStart("2.47.0-pre1", GrpcUrl))).IsTrue().Because("Grpc.Core.Api 2.23.0 to 2.46.6 name grpc/grpc; 2.47.0-pre1 onward name grpc/grpc-dotnet");
    }

    [Test]
    public async Task DiscoverAsync_TheOldestVersionsNameAThirdRepository_ThePreviousOneHasAStartToo()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", "https://github.com/first/lib"), ("1.1.0", "https://github.com/first/lib"), ("2.0.0", GrpcUrl), ("2.1.0", GrpcUrl), ("3.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        var start = new SourceStart("3.0.0", GrpcUrl) { PreviousStart = new SourceStart("2.0.0", "https://github.com/first/lib") };
        await Assert.That(hint!.Candidates.All(c => c.Start == start)).IsTrue();
    }

    [Test]
    [Arguments(GrpcDotnetUrl)]
    [Arguments("https://github.com/a/typo")]
    public async Task DiscoverAsync_OneOlderVersionNamesAnotherRepositoryThanThePrevious_ThePreviousOneKeepsNoStart(string oddUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", GrpcUrl), ("2.0.0", oddUrl), ("2.1.0", GrpcUrl), ("3.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start == new SourceStart("3.0.0", GrpcUrl))).IsTrue()
            .Because("one odd version is a mistake, and the versions below it still belong to the previous repository");
    }

    [Test]
    public async Task DiscoverAsync_ThePreviousProjectSiteIsOnGitHubToo_TheStartNamesTheRepository()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", "https://github.com/old/site"), ("1.1.0", "https://github.com/old/site"), ("2.0.0", GrpcDotnetUrl)));
        handler.AddResponse($"{LeafPrefix}2.0.0.json", Leaf(GrpcDotnetUrl, GrpcDotnetUrl));
        handler.AddResponse(LeafPrefix, Leaf("https://github.com/old/lib", "https://github.com/old/site"));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start == new SourceStart("2.0.0", "https://github.com/old/lib"))).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_ThePreviousRepositoryHoldsNoPackageNotes_TheWalkStopsThere()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", PagedIndex(2));
        handler.ThrowFor($"{PagePrefix}1.json", new HttpRequestException("connection reset"));
        handler.AddResponse($"{PagePrefix}2.json", Page(("4.5.0", "https://github.com/dotnet/corefx"), ("5.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start == new SourceStart("5.0.0", string.Empty))).IsTrue();
    }

    [Test]
    [Arguments("https://github.com/dotnet/corefx")]
    [Arguments("https://github.com/dotnet/coreclr")]
    public async Task DiscoverAsync_ThePreviousRepositoryHoldsNoPackageNotes_TheStartNamesNone(string previousUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(("4.5.0", previousUrl), ("5.0.0", "https://github.com/new/lib")));
        handler.AddResponse(LeafPrefix, Leaf("https://github.com/new/lib", SiteUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.Single(c => c.Kind == UrlKind.Repository).Start)
            .IsEqualTo(new SourceStart("5.0.0", string.Empty)).Because("its releases are of .NET Core, under the platform's version numbers");
    }

    [Test]
    public async Task DiscoverAsync_AVersionNamesNoRepository_TheWalkGoesOnPastIt()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", "https://github.com/old/lib"), ("2.0.0", SiteUrl), ("3.0.0", SiteUrl)));
        handler.AddResponse($"{LeafPrefix}3.0.0.json", Leaf("https://github.com/new/lib", SiteUrl));
        handler.AddResponse(LeafPrefix, Leaf(repositoryUrl: null, SiteUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.Single(c => c.Kind == UrlKind.Repository).Start)
            .IsEqualTo(new SourceStart("2.0.0", "https://github.com/old/lib"));
        await Assert.That(hint.Candidates.Single(c => c.Kind == UrlKind.Project).Start).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_NoOlderVersionNamesAnotherRepository_TheRepositoryHasNoStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(("1.0.0", GrpcDotnetUrl), ("2.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start is null)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_ProductRepositoryHasAStart_DotnetCoreHasNone()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("2.2.0", "https://github.com/aspnet/Logging"), ("9.0.0", "https://dot.net/")));
        handler.AddResponse(LeafPrefix, Leaf("https://github.com/dotnet/runtime", "https://dot.net/"));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.Single(c => c.Url == "https://github.com/dotnet/runtime").Start)
            .IsEqualTo(new SourceStart("9.0.0", "https://github.com/aspnet/Logging"));
        await Assert.That(hint.Candidates.Single(c => c.Url == "https://github.com/dotnet/core").Start).IsNull().Because("dotnet/runtime has no release before 5.0, but dotnet/core tags every .NET version");
    }

    [Test]
    public async Task DiscoverAsync_AnOlderLeafDoesNotParse_TheWalkGoesOnPastIt()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", "https://github.com/old/lib"), ("2.0.0", SiteUrl), ("3.0.0", SiteUrl)));
        handler.AddResponse($"{LeafPrefix}3.0.0.json", Leaf("https://github.com/new/lib", SiteUrl));
        handler.AddResponse($"{LeafPrefix}2.0.0.json", $$"""{ "projectUrl": "{{SiteUrl}}", "repository": "" }""");

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.Single(c => c.Kind == UrlKind.Repository).Start)
            .IsEqualTo(new SourceStart("2.0.0", "https://github.com/old/lib")).Because("older nuspecs wrote repository as a bare string, which will not read as an object on any retry");
    }

    [Test]
    [Arguments("https://github.com/old/repo", "https://github.com/old/project", "https://github.com/old/repo")]
    [Arguments(null, "https://github.com/old/project", "https://github.com/old/project")]
    [Arguments("https://github.com/old/repo", SiteUrl, "https://github.com/old/repo")]
    public async Task DiscoverAsync_AnOlderLeafNamesAnotherRepository_TheStartNamesIt(
        string? leafRepositoryUrl, string leafProjectUrl, string previousUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(("1.0.0", SiteUrl), ("2.0.0", SiteUrl)));
        handler.AddResponse($"{LeafPrefix}2.0.0.json", Leaf("https://github.com/new/lib", SiteUrl));
        handler.AddResponse($"{LeafPrefix}1.0.0.json", Leaf(leafRepositoryUrl, leafProjectUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.Single(c => c.Kind == UrlKind.Repository).Start)
            .IsEqualTo(new SourceStart("2.0.0", previousUrl)).Because("the 1.0.0 summary names no GitHub repository, so its leaf is read, and repository.url wins over projectUrl");
    }

    [Test]
    [Arguments("\"version\": \"not-a-version\", ")]
    [Arguments("")]
    public async Task DiscoverAsync_AnOlderEntryHasNoReadableVersion_TheWalkSkipsIt(string versionField)
    {
        var (discoverer, handler) = Create();
        var unversioned =
            $$"""{ "catalogEntry": { "@id": "{{LeafPrefix}}x.json", {{versionField}}"projectUrl": "https://github.com/other/lib" } }""";
        handler.AddResponse("package/index.json", $$"""
            { "items": [ { "items": [ {{Summary(("1.0.0", GrpcUrl))}}, {{unversioned}}, {{Summary(("2.0.0", GrpcDotnetUrl))}} ] } ] }
            """);
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start == new SourceStart("2.0.0", GrpcUrl))).IsTrue().Because("a listed version that is missing or does not parse cannot be placed below the source version");
    }

    [Test]
    public async Task DiscoverAsync_TheLeafCapRunsOutBeforeAnotherRepository_TheRepositoryHasNoStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", "https://github.com/old/lib"),
            ("2.0.0", SiteUrl), ("3.0.0", SiteUrl), ("4.0.0", SiteUrl), ("5.0.0", SiteUrl), ("6.0.0", SiteUrl),
            ("7.0.0", SiteUrl)));
        handler.AddResponse($"{LeafPrefix}7.0.0.json", Leaf("https://github.com/new/lib", SiteUrl));
        handler.AddResponse(LeafPrefix, Leaf(repositoryUrl: null, SiteUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start is null)).IsTrue().Because("the versions past the catalog-leaf cap may name the old repository already, so 1.0.0 cannot place the start");
        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsoluteUri == $"{LeafPrefix}2.0.0.json")).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_AnOlderVersionNamesTheRepositoryInOtherCase_TheRepositoryHasNoStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", Index(
            ("1.0.0", "https://github.com/GRPC/Grpc-Dotnet"), ("2.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start is null)).IsTrue().Because("GitHub folds case, so an older version naming the repository in other case names the same one");
    }

    [Test]
    public async Task DiscoverAsync_AnOlderPageFailsToLoad_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", PagedIndex(2));
        handler.ThrowFor($"{PagePrefix}1.json", new HttpRequestException("connection reset"));
        handler.AddResponse($"{PagePrefix}2.json", Page(("2.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        await Assert.That(async () => await DiscoverAsync(discoverer)).Throws<HttpRequestException>().Because("the failed page may hold the version that names another repository, so the answer is unknown: retry later");
    }

    [Test]
    public async Task DiscoverAsync_AnotherRepositoryLiesPastThePageCap_TheRepositoryHasNoStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("package/index.json", PagedIndex(12));
        handler.AddResponse($"{PagePrefix}1.json", Page(("1.0.0", GrpcUrl)));
        foreach (var page in Enumerable.Range(2, 11))
            handler.AddResponse($"{PagePrefix}{page}.json", Page(($"{page}.0.0", GrpcDotnetUrl)));
        handler.AddResponse(LeafPrefix, Leaf(GrpcDotnetUrl, GrpcDotnetUrl));

        var hint = await DiscoverAsync(discoverer);

        await Assert.That(hint!.Candidates.All(c => c.Start is null)).IsTrue();
        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsoluteUri == $"{PagePrefix}1.json")).IsFalse().Because("AWSSDK.S3 has 25 pages, none inlined; past the cap the walk cannot tell, so the repository applies to every version");
    }

    private static (NuGetEnrichmentSourceDiscoverer Discoverer, FakeHttpMessageHandler Handler) Create()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(FeedUrl, """
            { "version": "3.0.0", "resources": [
              { "@id": "https://api.nuget.org/v3/registration5/", "@type": "RegistrationsBaseUrl/3.6.0" } ] }
            """);
        var factory = new SingleClientHttpClientFactory(new HttpClient(handler));
        var serviceIndex = new NuGetServiceIndex(factory, TimeProvider.System, NullLogger<NuGetServiceIndex>.Instance);
        return (new NuGetEnrichmentSourceDiscoverer(serviceIndex, factory, new CapturingLogger<NuGetEnrichmentSourceDiscoverer>()), handler);
    }

    private static Task<EnrichmentHint?> DiscoverAsync(NuGetEnrichmentSourceDiscoverer discoverer) =>
        discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None);

    private static string Summary((string Version, string ProjectUrl) leaf) =>
        $$"""{ "catalogEntry": { "@id": "{{LeafPrefix}}{{leaf.Version}}.json", "version": "{{leaf.Version}}", "projectUrl": "{{leaf.ProjectUrl}}" } }""";

    private static string Index(params (string Version, string ProjectUrl)[] leaves) =>
        $$"""{ "items": [ { "items": [ {{string.Join(", ", leaves.Select(Summary))}} ] } ] }""";

    private static string PagedIndex(int pages) =>
        $$"""{ "items": [ {{string.Join(", ", Enumerable.Range(1, pages).Select(p => $$"""{ "@id": "{{PagePrefix}}{{p}}.json" }"""))}} ] }""";

    private static string Page(params (string Version, string ProjectUrl)[] leaves) =>
        $$"""{ "items": [ {{string.Join(", ", leaves.Select(Summary))}} ] }""";

    private static string Leaf(string? repositoryUrl, string projectUrl) => repositoryUrl is null
        ? $$"""{ "projectUrl": "{{projectUrl}}" }"""
        : $$"""{ "projectUrl": "{{projectUrl}}", "repository": { "url": "{{repositoryUrl}}" } }""";
}
