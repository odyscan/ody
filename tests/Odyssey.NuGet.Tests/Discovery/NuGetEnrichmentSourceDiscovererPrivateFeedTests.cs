using System.Net;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererPrivateFeedTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";

    private const string PrivateFeedUrl = "https://nuget.corp.example/v3/index.json";
    private const string PrivateRegistrationBaseUrl = "https://nuget.corp.example/v3/registration/";

    private static readonly AuthCredential FeedCredential = new("feed-token", CredentialScheme.BearerToken);

    private static bool CarriesTheCredential(HttpRequestMessage request) =>
        request.Headers.Authorization?.Parameter == "feed-token";

    [Test]
    public async Task DiscoverAsync_PrivateFeed_SendsTheCredentialToTheFeedsOwnOrigin()
    {
        const string leafUrl = "https://nuget.corp.example/v3/catalog/leaf.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(PrivateFeedUrl, ServiceIndexJson(PrivateRegistrationBaseUrl));
        handler.AddResponse("registration/internal.lib/index.json", RegistrationIndexWithSummaryLeaf(leafUrl));
        handler.AddResponse("catalog/leaf.json", CatalogLeafWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync("Internal.Lib", PrivateFeedUrl, FeedCredential, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.SentRequests).Count().IsEqualTo(3);
        await Assert.That(handler.SentRequests.All(CarriesTheCredential)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_CatalogLeafOnAnotherHost_IsFetchedWithoutTheCredential()
    {
        const string leafUrl = "https://catalog.elsewhere.example/leaf.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(PrivateFeedUrl, ServiceIndexJson(PrivateRegistrationBaseUrl));
        handler.AddResponse("registration/internal.lib/index.json", RegistrationIndexWithSummaryLeaf(leafUrl));
        handler.AddResponse("catalog.elsewhere.example", CatalogLeafWithRepository(GitHubUrl));

        await discoverer.DiscoverAsync("Internal.Lib", PrivateFeedUrl, FeedCredential, CancellationToken.None);

        var leafRequest = handler.SentRequests.Single(r => r.RequestUri!.Host == "catalog.elsewhere.example");
        await Assert.That(CarriesTheCredential(leafRequest)).IsFalse();
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task DiscoverAsync_PrivateFeedReadWithoutACredential_IsNotAWarning(HttpStatusCode status)
    {
        var logger = new CapturingLogger<NuGetEnrichmentSourceDiscoverer>();
        var (discoverer, handler) = Create(logger);
        handler.AddResponse(PrivateFeedUrl, status, string.Empty);

        var result = await discoverer.DiscoverAsync("Internal.Lib", PrivateFeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_CredentialRefused_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(PrivateFeedUrl, HttpStatusCode.Unauthorized, string.Empty);

        await Assert.That(async () => await discoverer.DiscoverAsync("Internal.Lib", PrivateFeedUrl, FeedCredential, CancellationToken.None))
            .Throws<HttpRequestException>().Because("a wrong or expired credential is a failure the caller retries, not a package with no sources");
    }
}
