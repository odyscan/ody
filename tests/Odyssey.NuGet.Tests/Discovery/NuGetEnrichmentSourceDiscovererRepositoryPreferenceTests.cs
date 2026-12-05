using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererRepositoryPreferenceTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";

    [Test]
    public async Task DiscoverAsync_NewerPrereleasesNameOnlyAProjectUrl_TheStableVersionsRepositoryWins()
    {
        string[] versions =
        [
            "7.0.3", "7.0.4",
            .. Enumerable.Range(1, 7).Select(i => $"8.0.0-preview.{i}"),
        ];
        var result = await DiscoverWithRepositoryOnAsync(versions, "7.0.4", RuntimeUrl);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([RuntimeUrl, DotnetCoreUrl, DotnetSiteUrl]).Because("Microsoft.NETCore.Platforms: seven 8.0 previews name only dot.net, and 7.0.4, the newest stable version, is the only one naming dotnet/runtime");
    }

    [Test]
    public async Task DiscoverAsync_OnlyTheNewestPrereleaseNamesTheRepository_ItWins()
    {
        string[] versions = ["12.0.1", "12.0.2", "12.0.3", "13.0.1", "13.0.2", "13.0.3", "13.0.4", "14.0.1-beta2"];
        var result = await DiscoverWithRepositoryOnAsync(versions, "14.0.1-beta2", GitHubUrl);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([GitHubUrl, DotnetSiteUrl]).Because("Newtonsoft.Json: only 14.0.1-beta2, the newest version, names the repository; its stable versions name only newtonsoft.com, and there are more of them than the cap");
    }

    [Test]
    public async Task DiscoverAsync_NewestVersionNamesOnlyAProjectUrl_AnOlderVersionsRepositoryWins()
    {
        var result = await DiscoverWithRepositoryOnAsync(["1.0.0", "2.0.0"], "1.0.0", GitHubUrl);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([GitHubUrl, DotnetSiteUrl]);
    }

    private static async Task<EnrichmentHint?> DiscoverWithRepositoryOnAsync(
        string[] versions, string repositoryVersion, string repositoryUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("package/index.json", RegistrationIndexWithVersions(versions));
        handler.AddResponse($"fx.{repositoryVersion}.json", CatalogLeafWithRepository(repositoryUrl));
        handler.AddResponse(FxLeafPrefix, ProjectUrlOnlyLeaf);
        return await discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None);
    }

    [Test]
    public async Task DiscoverAsync_NoRepositoryWithinTheCap_ReturnsTheNewestProjectUrl()
    {
        string[] versions = ["1.0.0", "2.0.0", "3.0.0", "4.0.0", "5.0.0", "6.0.0", "7.0.0"];
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("projectonly/index.json", RegistrationIndexWithVersions(versions));
        handler.AddResponse("fx.1.0.0.json", CatalogLeafWithRepository(GitHubUrl));
        handler.AddResponse("fx.7.0.0.json", """{ "projectUrl": "https://newest.example/" }""");
        handler.AddResponse(FxLeafPrefix, ProjectUrlOnlyLeaf);

        var result = await discoverer.DiscoverAsync("ProjectOnly", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo(["https://newest.example/"]);
        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsoluteUri.EndsWith("fx.1.0.0.json"))).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_OlderVersionFailsAfterAProjectUrl_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("projectthenfail/index.json", RegistrationIndexWithVersions("1.0.0", "2.0.0"));
        handler.ThrowFor("fx.1.0.0.json", new HttpRequestException("connection reset"));
        handler.AddResponse(FxLeafPrefix, ProjectUrlOnlyLeaf);

        await Assert.That(async () => await discoverer.DiscoverAsync("ProjectThenFail", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>().Because("the failed version may have named the repository, so the projectUrl is not known to be the answer");
    }

    [Test]
    public async Task DiscoverAsync_OnlyAnOlderPrereleaseNamesTheRepository_ItWins()
    {
        var result = await DiscoverWithRepositoryOnAsync(["1.0.0-beta.1", "1.0.0-beta.2"], "1.0.0-beta.1", GitHubUrl);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([GitHubUrl, DotnetSiteUrl]);
    }

    [Test]
    public async Task DiscoverAsync_NewestPageHoldsOnlyPrereleases_TheNextPagesStableRepositoryWins()
    {
        const string olderPage = "https://api.nuget.org/v3/registration5/platforms/page/1.json";
        const string newerPage = "https://api.nuget.org/v3/registration5/platforms/page/2.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("platforms/index.json", PagedRegistrationIndex(olderPage, newerPage));
        handler.AddResponse(newerPage, RegistrationPageWithVersions([.. Enumerable.Range(2, 6).Select(i => $"8.0.0-preview.{i}")]));
        handler.AddResponse(olderPage, RegistrationPageWithVersions("7.0.3", "7.0.4", "8.0.0-preview.1"));
        handler.AddResponse("fx.7.0.4.json", CatalogLeafWithRepository(RuntimeUrl));
        handler.AddResponse(FxLeafPrefix, ProjectUrlOnlyLeaf);

        var result = await discoverer.DiscoverAsync("Platforms", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([RuntimeUrl, DotnetCoreUrl, DotnetSiteUrl]).Because("the newest page of Microsoft.NETCore.Platforms holds only 8.0 previews; 7.0.4 is on the page before it");
    }
}
