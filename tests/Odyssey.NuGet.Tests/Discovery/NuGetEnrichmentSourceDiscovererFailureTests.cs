using System.Net;
using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererFailureTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";

    [Test]
    public async Task DiscoverAsync_ServiceIndexNotReachable_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, HttpStatusCode.ServiceUnavailable, string.Empty);

        await Assert.That(async () => await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>().Because("a failed read is not \"this package has no enrichment sources\", which null would mean");
    }

    [Test]
    public async Task DiscoverAsync_RegistrationIndexFails_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", HttpStatusCode.InternalServerError, string.Empty);

        await Assert.That(async () => await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    public async Task DiscoverAsync_CatalogLeafFailsAndNothingElseHasAUrl_Throws()
    {
        const string leafUrl = "https://api.nuget.org/v3/catalog0/data/2026.01.01.00.00.00/repoonly.1.0.0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("repoonly/index.json", RegistrationIndexWithSummaryLeaf(leafUrl));
        handler.ThrowFor("catalog0/data", new HttpRequestException("connection reset"));

        await Assert.That(async () => await discoverer.DiscoverAsync("RepoOnly", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>().Because("some of the walk could not be read and the rest held no URL: that is unknown, not empty");
    }

    [Test]
    public async Task DiscoverAsync_CancelledDuringTheRegistrationWalk_PropagatesRatherThanReturningNull()
    {
        var (discoverer, handler) = Create();
        using var cts = new CancellationTokenSource();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse(
            "fluentvalidation/index.json",
            PagedRegistrationIndex("https://api.nuget.org/v3/registration5/fluentvalidation/page/0.json"));
        handler.CancelAfter("fluentvalidation/index.json", cts);

        await Assert.That(async () =>
                await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task DiscoverAsync_PageFetchTimesOutWithoutCancellation_DegradesToAnOlderPage()
    {
        const string pageUrl = "https://api.nuget.org/v3/registration5/fluentvalidation/page/1.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", $$"""
            {
              "items": [
                { "items": [ { "catalogEntry": { "@id": "https://api.nuget.org/v3/catalog0/data/older.json" } } ] },
                { "@id": "{{pageUrl}}" }
              ]
            }
            """);
        handler.ThrowFor(
            pageUrl,
            new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));
        handler.AddResponse("catalog0/data/older.json", CatalogLeafWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl)).IsTrue().Because("HttpClient reports its own timeout as a TaskCanceledException, which must not pass for a cancelled scan");
    }

    [Test]
    public async Task DiscoverAsync_OnlyPageFailsToLoad_Throws()
    {
        const string pageUrl = "https://api.nuget.org/v3/registration5/fluentvalidation/page/0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", PagedRegistrationIndex(pageUrl));
        handler.AddResponse(pageUrl, HttpStatusCode.BadGateway, string.Empty);

        await Assert.That(async () => await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    public async Task DiscoverAsync_WhenCancelled_PropagatesCancellationRatherThanReturningNull()
    {
        var (discoverer, _) = Create();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task DiscoverAsync_NewestLeafFails_AnOlderVersionsRepositoryWins()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("package/index.json", RegistrationIndexWithVersions("1.0.0", "2.0.0"));
        handler.AddResponse("fx.2.0.0.json", HttpStatusCode.InternalServerError, string.Empty);
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([GitHubUrl, DotnetSiteUrl]);
    }

    [Test]
    public async Task DiscoverAsync_SeveralLeavesFailAndNothingAnswers_ThrowsTheFirstFailure()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("package/index.json", RegistrationIndexWithVersions("1.0.0", "2.0.0"));
        handler.ThrowFor("fx.2.0.0.json", new HttpRequestException("newest failed"));
        handler.ThrowFor("fx.1.0.0.json", new HttpRequestException("older failed"));

        var thrown = await Assert.That(async () => await discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();

        await Assert.That(thrown!.Message).IsEqualTo("newest failed");
    }
}
