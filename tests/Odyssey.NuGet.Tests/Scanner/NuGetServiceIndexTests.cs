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
        FakeCatalogHttpHandler handler, out SingleClientHttpClientFactory factory)
    {
        factory = new SingleClientHttpClientFactory(new HttpClient(handler));
        return new NuGetServiceIndex(factory, new CapturingLogger<NuGetServiceIndex>());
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
