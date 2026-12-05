using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// The GitHub enrichers attach the caller's credential on the <c>GitHub</c> and <c>Default</c> clients, so both
/// must follow redirects through <see cref="CredentialRedirectHandler"/>. The runtime does not strip a custom
/// API-key header on a cross-origin redirect.
/// </summary>
public sealed class IntegrationScannerRedirectSafetyTests
{
    [Test]
    [Arguments(GitHubReleasesEnricher.HttpClientName)]
    [Arguments(GitHubChangelogEnricher.HttpClientName)]
    public async Task AddIntegrationScanner_CredentialedClient_DisablesAutoRedirectOnPrimaryHandler(
        string clientName)
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(factory.CreateHandler(clientName));

        await Assert.That(primary.AllowAutoRedirect).IsFalse();
    }

    [Test]
    [Arguments(GitHubReleasesEnricher.HttpClientName)]
    [Arguments(GitHubChangelogEnricher.HttpClientName)]
    public async Task AddIntegrationScanner_CredentialedClient_InstallsCredentialRedirectHandler(
        string clientName)
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        var installed = HttpMessageHandlerChain.Contains<CredentialRedirectHandler>(
            factory.CreateHandler(clientName));

        await Assert.That(installed).IsTrue();
    }

    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddIntegrationScanner()
            .BuildServiceProvider();
}
