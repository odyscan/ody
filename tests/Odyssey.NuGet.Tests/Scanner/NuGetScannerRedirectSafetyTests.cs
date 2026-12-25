using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Security;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>
/// The NuGet clients follow redirects through <see cref="CredentialRedirectHandler"/>, so no credential,
/// including <c>X-NuGet-ApiKey</c>, survives a redirect to another host.
/// </summary>
public sealed class NuGetScannerRedirectSafetyTests
{
    [Test]
    [Arguments(NuGetFeed.HttpClientName)]
    [Arguments(NuGetFeed.PackageHttpClientName)]
    public async Task AddNuGetScanner_CredentialedClient_DisablesAutoRedirectOnPrimaryHandler(string clientName)
    {
        using var provider = BuildProvider();

        var primary = ResolvePrimaryHandler(provider, clientName);

        await Assert.That(primary.AllowAutoRedirect).IsFalse();
    }

    [Test]
    [Arguments(NuGetFeed.HttpClientName)]
    [Arguments(NuGetFeed.PackageHttpClientName)]
    public async Task AddNuGetScanner_CredentialedClient_InstallsCredentialRedirectHandler(string clientName)
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        var installed = HttpMessageHandlerChain.Contains<CredentialRedirectHandler>(
            factory.CreateHandler(clientName));

        await Assert.That(installed).IsTrue();
    }

    [Test]
    [Arguments(NuGetFeed.HttpClientName)]
    [Arguments(NuGetFeed.PublicFetchHttpClientName)]
    public async Task AddNuGetScanner_FeedClient_DecodesEveryCompression(string clientName)
    {
        using var provider = BuildProvider();

        var primary = ResolvePrimaryHandler(provider, clientName);

        await Assert.That(primary.AutomaticDecompression).IsEqualTo(DecompressionMethods.All).Because("nuget.org gzips its registrations, and a CDN may send brotli whatever was asked for");
    }

    [Test]
    [Arguments(NuGetFeed.HttpClientName)]
    [Arguments(NuGetFeed.PublicFetchHttpClientName)]
    public async Task AddNuGetScanner_FeedClient_TimesOutAfterTheConfiguredSeconds(string clientName)
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .Configure<NuGetScannerOptions>(o => o.RegistrationFetchTimeoutSeconds = 7)
            .AddNuGetScanner()
            .BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);

        await Assert.That(client.Timeout).IsEqualTo(TimeSpan.FromSeconds(7));
    }

    [Test]
    [Arguments(NuGetFeed.HttpClientName, 10)]
    [Arguments(NuGetFeed.PublicFetchHttpClientName, 10)]
    [Arguments(NuGetFeed.PackageHttpClientName, 100)]
    [Arguments(NuGetFeed.PublicPackageHttpClientName, 100)]
    public async Task AddNuGetScanner_CredentialedClient_CapsResponseBodySize(string clientName, int expectedMegabytes)
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        var bound = HttpMessageHandlerChain.Find<BoundedResponseHandler>(factory.CreateHandler(clientName));

        await Assert.That(bound).IsNotNull();
        await Assert.That(bound!.MaxResponseBytes).IsEqualTo(expectedMegabytes * 1024 * 1024);
    }

    [Test]
    [Arguments(NuGetFeed.HttpClientName)]
    [Arguments(NuGetFeed.PublicFetchHttpClientName)]
    [Arguments(NuGetFeed.PackageHttpClientName)]
    [Arguments(NuGetFeed.PublicPackageHttpClientName)]
    public async Task AddNuGetScanner_EveryClient_DisablesCookies(string clientName)
    {
        using var provider = BuildProvider();

        var primary = ResolvePrimaryHandler(provider, clientName);

        await Assert.That(primary.UseCookies).IsFalse().Because("one pooled handler serves every scan, so a shared cookie jar would replay one feed's session on another scan");
    }

    [Test]
    [Arguments(NuGetFeed.PublicFetchHttpClientName)]
    [Arguments(NuGetFeed.PublicPackageHttpClientName)]
    public async Task AddNuGetScanner_PublicFetchClient_ScreensAddressesAtConnectTime(string clientName)
    {
        using var provider = BuildProvider();

        var primary = ResolvePrimaryHandler(provider, clientName);

        await Assert.That(primary.ConnectCallback is not null).IsTrue().Because("the public-fetch client follows URLs the feed chose, so it is limited to public addresses everywhere");
        await Assert.That(primary.UseProxy).IsFalse();
    }

    [Test]
    public async Task AddNuGetScanner_FeedReadRedirectedOffOrigin_DropsTheCredential()
    {
        const string foreignUrl = "https://elsewhere.example/v3/index.json";
        var handler = new FakeCatalogHttpHandler()
            .AddRedirect(NuGetFeedJson.ServiceIndexUrl, foreignUrl)
            .AddResponse(foreignUrl, NuGetFeedJson.DefaultServiceIndex());
        var services = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNuGetScanner();
        services.AddHttpClient(NuGetFeed.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<INuGetServiceIndex>().GetRegistrationsBaseUrlAsync(
            NuGetFeedJson.ServiceIndexUrl,
            new AuthCredential("my-api-key", CredentialScheme.ApiKey),
            CancellationToken.None);

        await Assert.That(handler.RequestLog.Single(r => r.Url == NuGetFeedJson.ServiceIndexUrl).ApiKey).IsEqualTo("my-api-key");
        await Assert.That(handler.RequestLog.Single(r => r.Url == foreignUrl).ApiKey).IsNull();
    }

    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddNuGetScanner()
            .BuildServiceProvider();

    private static SocketsHttpHandler ResolvePrimaryHandler(IServiceProvider provider, string name)
    {
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        return HttpMessageHandlerChain.ResolvePrimaryHandler(factory.CreateHandler(name));
    }

    /// <summary>
    /// The feed URL is untrusted input, so the client is screened as <see cref="HostNamedBy.Tenant"/>. The
    /// proxy setting is what tells it apart from a client left on the floor.
    /// </summary>
    [Test]
    [Arguments(NuGetFeed.HttpClientName, Tenancy.MultiTenant, true)]
    [Arguments(NuGetFeed.HttpClientName, Tenancy.SingleTenant, false)]
    [Arguments(NuGetFeed.PackageHttpClientName, Tenancy.MultiTenant, true)]
    [Arguments(NuGetFeed.PackageHttpClientName, Tenancy.SingleTenant, false)]
    public async Task AddNuGetScanner_FeedClient_IsScreenedAsUntrustedInput(
        string clientName, Tenancy tenancy, bool expectScreenedAboveTheFloor)
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddTenancy(tenancy)
            .AddNuGetScanner()
            .BuildServiceProvider();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(clientName));

        await Assert.That(primary.UseProxy).IsEqualTo(!expectScreenedAboveTheFloor);
    }
}
