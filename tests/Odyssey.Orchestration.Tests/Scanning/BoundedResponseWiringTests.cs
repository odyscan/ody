using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;
using Odyssey.Tests.Common;
using Odyssey.Npm.Scanner;
using Odyssey.NuGet.Scanner;
using Odyssey.Orchestration.Advisories;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// Every outbound client the scanner registers carries the response-size bound meant for it. An unbounded
/// client looks the same as a bounded one until a hostile host answers.
/// </summary>
/// <remarks>Listed by hand: <c>IHttpClientFactory</c> lists no registrations. A new client gets the default.</remarks>
public sealed class BoundedResponseWiringTests
{
    /// <summary>The exact cap: a client left on the default when it needs more fails only in production.</summary>
    [Test]
    [Arguments("GitHub", CredentialSafeHttpClientBuilderExtensions.DefaultMaxResponseBytes)]
    [Arguments("Default", CredentialSafeHttpClientBuilderExtensions.DefaultMaxResponseBytes)]
    [Arguments("EnrichmentProber", CredentialSafeHttpClientBuilderExtensions.DefaultMaxResponseBytes)]
    [Arguments(NpmScannerServiceCollectionExtensions.SearchClientName, CredentialSafeHttpClientBuilderExtensions.DefaultMaxResponseBytes)]
    [Arguments("NuGetFeed", NuGetScannerServiceCollectionExtensions.MaxResponseBytes)]
    [Arguments("NuGetFeed.PublicFetch", NuGetScannerServiceCollectionExtensions.MaxResponseBytes)]
    [Arguments(NpmScannerServiceCollectionExtensions.RegistryClientName, NpmRegistryClient.MaxPackumentBytes)]
    public async Task ScannerClient_CarriesItsOwnCap(string clientName, int expected)
    {
        var bound = FindBound(clientName);

        await Assert.That(bound).IsNotNull();
        await Assert.That(bound!.MaxResponseBytes).IsEqualTo(expected);
    }

    [Test]
    public async Task AdvisoryClient_IsBounded()
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddOsvAdvisoryClient(TimeSpan.FromSeconds(30))
            .BuildServiceProvider();

        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(nameof(IOsvAdvisoryClient));

        var bound = HttpMessageHandlerChain.Find<BoundedResponseHandler>(handler);

        await Assert.That(bound).IsNotNull();
        await Assert.That(bound!.MaxResponseBytes)
            .IsEqualTo(CredentialSafeHttpClientBuilderExtensions.DefaultMaxResponseBytes);
        await Assert.That(HttpMessageHandlerChain.ResolvePrimaryHandler(handler).AllowAutoRedirect).IsFalse();
    }

    /// <summary>
    /// The scrubber follows redirects, so a bound outside it would see only the final response and leave
    /// every hop before it unbounded.
    /// </summary>
    [Test]
    public async Task AddIntegrationScanner_TheBound_SitsInsideTheRedirectScrubber()
    {
        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("GitHub");

        var scrubber = HttpMessageHandlerChain.Find<CredentialRedirectHandler>(handler);

        await Assert.That(scrubber).IsNotNull();
        await Assert.That(HttpMessageHandlerChain.Find<BoundedResponseHandler>(scrubber!)).IsNotNull();
    }

    private static BoundedResponseHandler? FindBound(string clientName)
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        return HttpMessageHandlerChain.Find<BoundedResponseHandler>(factory.CreateHandler(clientName));
    }

    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddIntegrationScanner()
            .BuildServiceProvider();
}
