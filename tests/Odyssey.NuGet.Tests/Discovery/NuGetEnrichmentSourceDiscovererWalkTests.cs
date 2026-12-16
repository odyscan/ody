using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererWalkTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";

    private static string RegistrationIndexWithUrllessLeaves(int count, string leafUrlPrefix) =>
        RegistrationIndexFromLeaves(Enumerable.Range(0, count)
            .Select(i => $$"""{ "catalogEntry": { "@id": "{{leafUrlPrefix}}{{i}}.json" } }"""));

    [Test]
    public async Task DiscoverAsync_ManyUrllessVersions_StopsDereferencingLeavesAtTheCap()
    {
        const string leafPrefix = "https://api.nuget.org/v3/catalog0/data/urlless.";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("urlless/index.json", RegistrationIndexWithUrllessLeaves(20, leafPrefix));
        handler.AddResponse("catalog0/data/urlless.", "{}");

        var result = await discoverer.DiscoverAsync("Urlless", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();

        var leafRequests = handler.SentRequests.Count(
            r => r.RequestUri!.AbsoluteUri.Contains("catalog0/data/urlless.", StringComparison.Ordinal));
        await Assert.That(leafRequests).IsEqualTo(5).Because("scan looks up every package's sources before it polls, so one package must not hold up the rest");
    }

    private static string TwoPageRegistrationIndexOlderPageHasUrl(string olderProjectUrl) => $$"""
        {
          "items": [
            {
              "items": [
                { "catalogEntry": { "projectUrl": "{{olderProjectUrl}}" } }
              ]
            },
            {
              "items": [
                { "catalogEntry": { "projectUrl": null } }
              ]
            }
          ]
        }
        """;

    [Test]
    public async Task DiscoverAsync_NewestPageYieldsNothing_FallsBackToAnEarlierPage()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse(
            "fluentvalidation/index.json",
            TwoPageRegistrationIndexOlderPageHasUrl("https://fluentvalidation.net"));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://fluentvalidation.net" && c.Kind == UrlKind.Project)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PrereleasesSpanMoreThanTwoPages_ReadsThemBeforeTheThirdPage()
    {
        const string oldestPage = "https://api.nuget.org/v3/registration5/prereleases/page/1.json";
        const string olderPage = "https://api.nuget.org/v3/registration5/prereleases/page/2.json";
        const string newestPage = "https://api.nuget.org/v3/registration5/prereleases/page/3.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("prereleases/index.json", PagedRegistrationIndex(oldestPage, olderPage, newestPage));
        handler.AddResponse(newestPage, RegistrationPageWithVersions("1.0.0-rc.1", "1.0.0-rc.2"));
        handler.AddResponse(olderPage, RegistrationPageWithVersions("1.0.0-beta.1", "1.0.0-beta.2"));
        handler.AddResponse(oldestPage, RegistrationPageWithVersions("1.0.0-alpha.1"));
        handler.AddResponse("fx.1.0.0-beta.2.json", CatalogLeafWithRepository(GitHubUrl));
        handler.AddResponse(FxLeafPrefix, ProjectUrlOnlyLeaf);

        var result = await discoverer.DiscoverAsync("Prereleases", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([GitHubUrl, DotnetSiteUrl]);
        var sent = handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri).ToList();
        await Assert.That(sent.FindIndex(u => u.EndsWith("fx.1.0.0-beta.2.json"))).IsLessThan(sent.IndexOf(oldestPage)).Because("the third page is read only afterwards, by the walk for the repository start");
    }

    [Test]
    public async Task DiscoverAsync_PrereleasesReadBeforeTheThirdPage_AreNotReadAgain()
    {
        const string oldestPage = "https://api.nuget.org/v3/registration5/prereleases/page/1.json";
        const string olderPage = "https://api.nuget.org/v3/registration5/prereleases/page/2.json";
        const string newestPage = "https://api.nuget.org/v3/registration5/prereleases/page/3.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("prereleases/index.json", PagedRegistrationIndex(oldestPage, olderPage, newestPage));
        handler.AddResponse(newestPage, RegistrationPageWithVersions("1.0.0-rc.1", "1.0.0-rc.2"));
        handler.AddResponse(olderPage, RegistrationPageWithVersions("1.0.0-beta.1"));
        handler.AddResponse(oldestPage, RegistrationPageWithVersions("1.0.0-alpha.1"));
        handler.AddResponse(FxLeafPrefix, "{}");

        await discoverer.DiscoverAsync("Prereleases", FeedUrl, AuthCredential.None, CancellationToken.None);

        var leafReads = handler.SentRequests
            .Select(r => r.RequestUri!.AbsoluteUri)
            .Where(u => u.StartsWith(FxLeafPrefix, StringComparison.Ordinal));
        string[] eachOnce = ["rc.2", "rc.1", "beta.1", "alpha.1"];
        await Assert.That(leafReads).IsEquivalentTo(eachOnce.Select(v => $"{FxLeafPrefix}1.0.0-{v}.json")).Because("past two page requests the prereleases are read before the next page, and must not be read again at the end");
    }

    [Test]
    public async Task DiscoverAsync_OnlyAVersionPastTheCapNamesAUrl_ItsProjectUrlWins()
    {
        const string oldestUrl = "https://oldest.example/";
        string[] newerLeaves = [.. Enumerable.Range(2, 6)
            .Select(i => $$"""{ "catalogEntry": { "@id": "{{FxLeafPrefix}}{{i}}.0.0.json", "version": "{{i}}.0.0" } }""")];
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("package/index.json", RegistrationIndexFromLeaves([
            $$"""{ "catalogEntry": { "@id": "{{FxLeafPrefix}}1.0.0.json", "version": "1.0.0", "projectUrl": "{{oldestUrl}}" } }""",
            .. newerLeaves,
        ]));
        handler.AddResponse(FxLeafPrefix, "{}");

        var result = await discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([oldestUrl]).Because("every version names only a summary projectUrl, except the oldest, which the walk reaches past the cap");
        await Assert.That(handler.SentRequests.Count(r => r.RequestUri!.AbsoluteUri.StartsWith(FxLeafPrefix, StringComparison.Ordinal)))
            .IsEqualTo(5);
    }

    [Test]
    [Arguments(ProjectUrlOnlyLeaf, new[] { "1.0.0", "2.0.0", "3.0.0", "4.0.0", "5.0.0", "6.0.0" })]
    [Arguments(VmrLeaf, new[] { "5.0.0", "6.0.0", "7.0.0", "8.0.0", "9.0.0", "10.0.0" })]
    public async Task DiscoverAsync_CapReachedWithAHint_DoesNotFetchAnOlderPage(string leaf, string[] versions)
    {
        const string olderPage = "https://api.nuget.org/v3/registration5/package/page/1.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("package/index.json",
            $$"""{ "items": [ { "@id": "{{olderPage}}" }, { "items": [ {{string.Join(", ", versions.Select(VersionLeaf))}} ] } ] }""");
        handler.AddResponse(olderPage, RegistrationPageWithVersions("0.1.0"));
        handler.AddResponse(FxLeafPrefix, leaf);

        var result = await discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsoluteUri == olderPage)).IsFalse().Because("the newest page is inlined and holds six versions, one past the cap; the older page is not inlined");
    }
}
