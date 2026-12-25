using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.Scanner.Tests.Fakes.NuGetFeedJson;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>
/// Every NuGet feed read starts at the service index, so every request goes through the
/// <see cref="IHttpClientFactory"/> clients, never an SDK's own HTTP stack.
/// </summary>
public sealed class NuGetServiceIndexTests
{
    private static NuGetServiceIndex CreateServiceIndex(
        FakeCatalogHttpHandler handler, out SingleClientHttpClientFactory factory, TimeProvider? clock = null)
    {
        factory = new SingleClientHttpClientFactory(new HttpClient(handler));
        return new NuGetServiceIndex(factory, clock ?? TimeProvider.System, new CapturingLogger<NuGetServiceIndex>());
    }

    private static FakeCatalogHttpHandler FeedWithOneVersion() =>
        new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, DefaultServiceIndex())
            .AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(Entry("1.0.0")));

    [Test]
    public async Task GetRegistrationClientAsync_ReadsTheFeedThroughTheHttpClientFactory()
    {
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out var factory);

        var client = await serviceIndex.GetRegistrationClientAsync(
            ServiceIndexUrl, AuthCredential.None, CancellationToken.None);
        var versions = await client.GetAllVersionsAsync("Pkg", CancellationToken.None);

        await Assert.That(versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0"]);
        await Assert.That(handler.RequestLog.Select(r => r.Url))
            .IsEquivalentTo([ServiceIndexUrl, RegistrationIndexUrl("Pkg")]);
        await Assert.That(factory.RequestedNames).All().Satisfy(n => n.IsEqualTo(NuGetFeed.HttpClientName));
    }

    /// <summary>
    /// An HTTP cache keyed by URL alone would hand a caller with a wrong credential another caller's private
    /// metadata.
    /// </summary>
    [Test]
    public async Task GetRegistrationClientAsync_SecondCredential_IsNotServedTheFirstCredentialsResponse()
    {
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _);

        foreach (var token in new[] { "token-a", "token-b" })
        {
            var client = await serviceIndex.GetRegistrationClientAsync(
                ServiceIndexUrl, new AuthCredential(token, CredentialScheme.BearerToken), CancellationToken.None);
            await client.GetAllVersionsAsync("Pkg", CancellationToken.None);
        }

        var registrationReads = handler.RequestLog.Where(r => r.Url == RegistrationIndexUrl("Pkg")).ToList();
        await Assert.That(registrationReads.Select(r => r.Authorization?.Parameter))
            .IsEquivalentTo(new string?[] { "token-a", "token-b" });
    }

    [Test]
    public async Task GetRegistrationClientAsync_VersionsListedThenEachLookedUp_ReadsTheIndexAndPagesOnce()
    {
        const string pageUrl = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/9.0.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, DefaultServiceIndex())
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration(pageUrl))
            .AddResponse(pageUrl, RegistrationPage(pageUrl, Entry("1.0.0"), Entry("2.0.0")));
        var serviceIndex = CreateServiceIndex(handler, out _);

        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);
        var found = await (await OpenAsync(serviceIndex, "token")).GetVersionAsync("Pkg", "1.0.0", CancellationToken.None);
        var entryUrl = await (await OpenAsync(serviceIndex, "token")).FindCatalogEntryUrlAsync("Pkg", "2.0.0", CancellationToken.None);

        await Assert.That(found?.Version).IsEqualTo("1.0.0");
        await Assert.That(entryUrl).IsEqualTo("https://feed.example.com/v3/catalog0/data/pkg.2.0.0.json");
        await Assert.That(handler.RequestLog.Select(r => r.Url))
            .IsEquivalentTo([ServiceIndexUrl, RegistrationIndexUrl("Pkg"), pageUrl]);
    }

    [Test]
    public async Task GetRegistrationClientAsync_VersionsListedAgain_AsksTheFeedAgain()
    {
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _);

        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);
        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);

        await Assert.That(RegistrationReads(handler)).IsEqualTo(2)
            .Because("a second scan in one process must see a version published since the first");
    }

    [Test]
    public async Task GetRegistrationClientAsync_OtherCredentialLooksAVersionUp_AsksTheFeedItself()
    {
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _);

        await (await OpenAsync(serviceIndex, "token-a")).GetAllVersionsAsync("Pkg", CancellationToken.None);
        await (await OpenAsync(serviceIndex, "token-b")).GetVersionAsync("Pkg", "1.0.0", CancellationToken.None);

        await Assert.That(RegistrationReads(handler)).IsEqualTo(2)
            .Because("one user's private feed read must never be served to another");
    }

    [Test]
    public async Task GetRegistrationClientAsync_ListOverTheSizeLimit_IsReadButNotKept()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, DefaultServiceIndex())
            .AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(
                Entry("1.0.0", new { description = new string('x', NuGetRegistrationCache.MaxDocumentBytes) })));
        var serviceIndex = CreateServiceIndex(handler, out _);

        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);
        var found = await (await OpenAsync(serviceIndex, "token")).GetVersionAsync("Pkg", "1.0.0", CancellationToken.None);

        await Assert.That(found?.Version).IsEqualTo("1.0.0");
        await Assert.That(RegistrationReads(handler)).IsEqualTo(2)
            .Because("a feed picks its documents' size, so big ones must not pile up in memory");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task GetRegistrationClientAsync_ListGrowsTooBigOrGoesAway_ForgetsTheOldOne(bool goesAway)
    {
        var registration = InlinedRegistration(Entry("1.0.0"));
        var http = new StubHandler(request => request.RequestUri!.AbsoluteUri == ServiceIndexUrl
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(DefaultServiceIndex()) }
            : registration.Length == 0
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(registration) });
        var serviceIndex = new NuGetServiceIndex(
            new SingleClientHttpClientFactory(new HttpClient(http)), TimeProvider.System, new CapturingLogger<NuGetServiceIndex>());
        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);

        registration = goesAway
            ? string.Empty
            : InlinedRegistration(Entry("2.0.0", new { description = new string('x', NuGetRegistrationCache.MaxDocumentBytes) }));
        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);
        var old = await (await OpenAsync(serviceIndex, "token")).GetVersionAsync("Pkg", "1.0.0", CancellationToken.None);

        await Assert.That(old).IsNull();
    }

    [Test]
    [Arguments(ServiceIndexUrl, "token-b")]
    [Arguments("https://feed.example.com/other/index.json", "token-a")]
    public async Task GetRegistrationClientAsync_PageReadByAnotherCallerOrFeed_IsNotShared(string otherFeed, string otherToken)
    {
        const string pageUrl = "https://feed.example.com/v3/registration5-gz-semver2/pkg/page/1.0.0/9.0.0.json";
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, DefaultServiceIndex())
            .AddResponse("https://feed.example.com/other/index.json", DefaultServiceIndex())
            .AddResponse(RegistrationIndexUrl("Pkg"), PagedRegistration(pageUrl))
            .AddResponse(pageUrl, RegistrationPage(pageUrl, Entry("1.0.0")));
        var serviceIndex = CreateServiceIndex(handler, out _);
        await (await OpenAsync(serviceIndex, "token-a")).GetAllVersionsAsync("Pkg", CancellationToken.None);

        var other = await serviceIndex.GetRegistrationClientAsync(
            otherFeed, new AuthCredential(otherToken, CredentialScheme.BearerToken), CancellationToken.None);
        await other.GetVersionAsync("Pkg", "1.0.0", CancellationToken.None);

        await Assert.That(handler.RequestLog.Count(r => r.Url == pageUrl)).IsEqualTo(2);
    }

    [Test]
    public async Task GetRegistrationClientAsync_KeptListExpires_AsksTheFeedAgain()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _, clock);
        await (await OpenAsync(serviceIndex, "token")).GetAllVersionsAsync("Pkg", CancellationToken.None);

        clock.Advance(NuGetRegistrationCache.Duration + TimeSpan.FromSeconds(1));
        await (await OpenAsync(serviceIndex, "token")).GetVersionAsync("Pkg", "1.0.0", CancellationToken.None);

        await Assert.That(RegistrationReads(handler)).IsEqualTo(2);
    }

    private static Task<INuGetRegistrationClient> OpenAsync(NuGetServiceIndex serviceIndex, string token) =>
        serviceIndex.GetRegistrationClientAsync(
            ServiceIndexUrl, new AuthCredential(token, CredentialScheme.BearerToken), CancellationToken.None);

    private static int RegistrationReads(FakeCatalogHttpHandler handler) =>
        handler.RequestLog.Count(r => r.Url == RegistrationIndexUrl("Pkg"));

    [Test]
    public async Task GetRegistrationClientAsync_SameFeedAndCredential_ReadsTheServiceIndexOnce()
    {
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _);
        var credential = new AuthCredential("token-a", CredentialScheme.BearerToken);

        await serviceIndex.GetRegistrationClientAsync(ServiceIndexUrl, credential, CancellationToken.None);
        await serviceIndex.GetSearchClientAsync(ServiceIndexUrl, credential, CancellationToken.None);
        await serviceIndex.GetRegistrationsBaseUrlAsync(ServiceIndexUrl, credential, CancellationToken.None);

        await Assert.That(handler.RequestLog.Count(r => r.Url == ServiceIndexUrl)).IsEqualTo(1);
    }

    /// <summary>A private feed may answer each credential with its own resource URLs.</summary>
    [Test]
    public async Task GetRegistrationClientAsync_OtherCredential_ReadsTheServiceIndexAgain()
    {
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _);

        foreach (var token in new[] { "token-a", "token-b" })
        {
            await serviceIndex.GetRegistrationClientAsync(
                ServiceIndexUrl, new AuthCredential(token, CredentialScheme.BearerToken), CancellationToken.None);
        }

        await Assert.That(handler.RequestLog.Where(r => r.Url == ServiceIndexUrl).Select(r => r.Authorization?.Parameter))
            .IsEquivalentTo(new string?[] { "token-a", "token-b" });
    }

    /// <summary>
    /// The credential goes out as <see cref="AuthCredential.ApplyTo"/> writes it, on the first request rather
    /// than after a 401.
    /// </summary>
    [Test]
    public async Task GetRegistrationClientAsync_SendsTheCredentialAsItsSchemeSays()
    {
        var credentials = new[]
        {
            new AuthCredential("pat", CredentialScheme.BasicPassword, Username: "alice"),
            new AuthCredential("bearer", CredentialScheme.BearerToken),
            new AuthCredential("api-key", CredentialScheme.ApiKey),
        };
        var handler = FeedWithOneVersion();
        var serviceIndex = CreateServiceIndex(handler, out _);

        foreach (var credential in credentials)
        {
            var client = await serviceIndex.GetRegistrationClientAsync(ServiceIndexUrl, credential, CancellationToken.None);
            await client.GetAllVersionsAsync("Pkg", CancellationToken.None);
        }

        var reads = handler.RequestLog.Where(r => r.Url == RegistrationIndexUrl("Pkg")).ToList();
        await Assert.That(reads[0].Authorization)
            .IsEqualTo(new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("alice:pat"))));
        await Assert.That(reads[1].Authorization).IsEqualTo(new AuthenticationHeaderValue("Bearer", "bearer"));
        await Assert.That(reads[2].ApiKey).IsEqualTo("api-key");
    }

    /// <summary>
    /// nuget.org serves search from another host than its service index. A host the feed named gets no
    /// credential and only public addresses.
    /// </summary>
    [Test]
    public async Task GetSearchClientAsync_SearchOnAnotherOrigin_GoesAnonymouslyOnThePublicFetchClient()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, DefaultServiceIndex())
            .AddResponse(SearchUrl, SearchResponse());
        var serviceIndex = CreateServiceIndex(handler, out var factory);

        var client = await serviceIndex.GetSearchClientAsync(
            ServiceIndexUrl, new AuthCredential("secret", CredentialScheme.BearerToken), CancellationToken.None);
        await client.SearchAsync("json", skip: 0, take: 10, CancellationToken.None);

        var urls = handler.RequestLog.Select(r => r.Url).ToList();
        var search = handler.RequestLog.Single(r => r.Url.StartsWith(SearchUrl, StringComparison.Ordinal));
        await Assert.That(search.Authorization).IsNull();
        await Assert.That(factory.NameForRequestTo(urls, search.Url)).IsEqualTo(NuGetFeed.PublicFetchHttpClientName);
        await Assert.That(factory.NameForRequestTo(urls, ServiceIndexUrl)).IsEqualTo(NuGetFeed.HttpClientName);
    }

    [Test]
    public async Task GetRegistrationsBaseUrlAsync_PrefersTheSemVer2Hive()
    {
        var handler = new FakeCatalogHttpHandler().AddResponse(ServiceIndexUrl, ServiceIndex(
            ("RegistrationsBaseUrl/3.4.0", "https://feed.example.com/v3/registration5-gz/"),
            ("RegistrationsBaseUrl/3.6.0", RegistrationsBaseUrl),
            ("RegistrationsBaseUrl", "https://feed.example.com/v3/registration5/")));
        var serviceIndex = CreateServiceIndex(handler, out _);

        var url = await serviceIndex.GetRegistrationsBaseUrlAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(url).IsEqualTo(RegistrationsBaseUrl);
    }

    /// <summary>The protocol lets a resource's <c>@type</c> be an array.</summary>
    [Test]
    public async Task GetRegistrationsBaseUrlAsync_ResourceTypedAsAnArray_IsFound()
    {
        var handler = new FakeCatalogHttpHandler().AddResponse(ServiceIndexUrl, """
            {
              "version": "3.0.0",
              "resources": [
                { "@id": "https://feed.example.com/v3/other", "@type": ["Other/1.0.0", "Other"] },
                { "@id": "https://feed.example.com/v3/registration5-gz-semver2/", "@type": ["RegistrationsBaseUrl/3.6.0", "RegistrationsBaseUrl"] }
              ]
            }
            """);
        var serviceIndex = CreateServiceIndex(handler, out _);

        var url = await serviceIndex.GetRegistrationsBaseUrlAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(url).IsEqualTo(RegistrationsBaseUrl);
    }

    [Test]
    public async Task GetRegistrationClientAsync_FeedWithoutARegistrationResource_ThrowsCapabilityException()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, ServiceIndex(("SearchQueryService/3.5.0", SearchUrl)));
        var serviceIndex = CreateServiceIndex(handler, out _);

        await Assert.That(async () => await serviceIndex.GetRegistrationClientAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None))
            .Throws<NuGetFeedCapabilityException>();
    }

    [Test]
    public async Task GetSearchClientAsync_FeedWithoutASearchResource_ThrowsCapabilityException()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, ServiceIndex(("RegistrationsBaseUrl/3.6.0", RegistrationsBaseUrl)));
        var serviceIndex = CreateServiceIndex(handler, out _);

        await Assert.That(async () => await serviceIndex.GetSearchClientAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None))
            .Throws<NuGetFeedCapabilityException>();
    }

    [Test]
    public async Task GetMetadataClientAsync_FeedWithoutASearchResource_ReadsDetailsButCannotSearch()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, ServiceIndex(("RegistrationsBaseUrl/3.6.0", RegistrationsBaseUrl)))
            .AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(Entry("1.0.0")));
        var serviceIndex = CreateServiceIndex(handler, out _);

        var client = await serviceIndex.GetMetadataClientAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That((await client.GetPackageDetailsAsync("Pkg", CancellationToken.None))?.Version).IsEqualTo("1.0.0");
        await Assert.That(client is INuGetSearchClient).IsFalse().Because("internal and proxy feeds often have no search service");
    }

    [Test]
    public async Task GetMetadataClientAsync_FeedWithoutARegistrationResource_ThrowsCapabilityException()
    {
        var handler = new FakeCatalogHttpHandler()
            .AddResponse(ServiceIndexUrl, ServiceIndex(("SearchQueryService/3.5.0", SearchUrl)));
        var serviceIndex = CreateServiceIndex(handler, out _);

        await Assert.That(async () => await serviceIndex.GetMetadataClientAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None))
            .Throws<NuGetFeedCapabilityException>();
    }

    /// <summary>Saying only V3 is supported beats a parse error nobody can act on.</summary>
    [Test]
    [Arguments("""{"d":{"EntitySets":["Packages"]}}""")]
    [Arguments("""{"version":"2.0.0","resources":[]}""")]
    public async Task GetRegistrationClientAsync_NotAV3ServiceIndex_ThrowsCapabilityException(string body)
    {
        var handler = new FakeCatalogHttpHandler().AddResponse(ServiceIndexUrl, body);
        var serviceIndex = CreateServiceIndex(handler, out _);

        await Assert.That(async () => await serviceIndex.GetRegistrationClientAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None))
            .Throws<NuGetFeedCapabilityException>();
    }

    [Test]
    public async Task GetRegistrationClientAsync_NoServiceIndexAtTheUrl_ThrowsCapabilityException()
    {
        var serviceIndex = CreateServiceIndex(new FakeCatalogHttpHandler(), out _);

        await Assert.That(async () => await serviceIndex.GetRegistrationClientAsync(ServiceIndexUrl, AuthCredential.None, CancellationToken.None))
            .Throws<NuGetFeedCapabilityException>();
    }

    [Test]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.Unauthorized)]
    public async Task GetRegistrationClientAsync_ServiceIndexFails_ThrowsHttpRequestExceptionWithoutTheCredential(
        HttpStatusCode status)
    {
        const string urlWithSecret = "https://user:hunter2@feed.example.com/v3/index.json";
        var handler = new FakeCatalogHttpHandler().AddStatus("feed.example.com/v3/index.json", status);
        var serviceIndex = CreateServiceIndex(handler, out _);

        var ex = await Assert.That(async () => await serviceIndex.GetRegistrationClientAsync(urlWithSecret, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();

        await Assert.That(ex!.StatusCode).IsEqualTo(status);
        await Assert.That(ex.Message).DoesNotContain("hunter2");
    }
}
