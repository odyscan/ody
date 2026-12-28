using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Scanning.Probers;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

/// <summary>
/// The prober fetches URLs from package metadata, so the package's publisher picks the host. Its client
/// screens addresses on the connection, the only place that also covers redirect hops.
/// </summary>
public sealed class EnrichmentProberWiringTests
{
    private const string ClientName = "EnrichmentProber";

    [Test]
    public async Task AddEnrichmentProber_Client_ScreensAddressesAtConnectTime()
    {
        using var provider = BuildProvider();

        await Assert.That(ResolvePrimaryHandler(provider).ConnectCallback is not null).IsTrue();
    }

    [Test]
    public async Task AddEnrichmentProber_Client_DisablesAutoRedirectOnPrimaryHandler()
    {
        using var provider = BuildProvider();

        await Assert.That(ResolvePrimaryHandler(provider).AllowAutoRedirect).IsFalse();
    }

    [Test]
    public async Task AddEnrichmentProber_Client_InstallsCredentialRedirectHandler()
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        var installed = HttpMessageHandlerChain.Contains<CredentialRedirectHandler>(
            factory.CreateHandler(ClientName));

        await Assert.That(installed).IsTrue()
            .Because("refusing redirects would drop every candidate behind an http-to-https or apex-to-www 301, common for a homepage");
    }

    [Test]
    public async Task AddEnrichmentProber_Client_DisablesCookies()
    {
        using var provider = BuildProvider();

        await Assert.That(ResolvePrimaryHandler(provider).UseCookies).IsFalse();
    }

    /// <summary>The client factory rotates handlers, so each one must read the hosts the process parked.</summary>
    [Test]
    public async Task AddEnrichmentProber_Client_SkipsAHostTheProcessParked()
    {
        using var provider = BuildProvider();
        provider.GetRequiredService<RateLimitedHosts>().Limit(
            new HttpRequestMessage(HttpMethod.Get, "https://raw.githubusercontent.com/"), new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        await Assert.That(async () => await client.GetAsync("https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md"))
            .Throws<HostRateLimitedException>();
    }

    [Test]
    public async Task AddEnrichmentProber_CalledTwice_StillScreensAddresses()
    {
        var services = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddEnrichmentProber();
        services.AddEnrichmentProber();

        using var provider = services.BuildServiceProvider();

        await Assert.That(ResolvePrimaryHandler(provider).ConnectCallback is not null).IsTrue()
            .Because("both composition roots call AddEnrichmentProber");
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddEnrichmentProber();
        return services.BuildServiceProvider();
    }

    private static SocketsHttpHandler ResolvePrimaryHandler(IServiceProvider provider)
    {
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        return HttpMessageHandlerChain.ResolvePrimaryHandler(factory.CreateHandler(ClientName));
    }
}
