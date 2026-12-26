using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Npm.PublicApi;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmScannerRedirectSafetyTests
{
    [Test]
    [Arguments(NpmScannerServiceCollectionExtensions.RegistryClientName)]
    [Arguments(NpmScannerServiceCollectionExtensions.SearchClientName)]
    [Arguments(NpmPackageDownloader.ClientName)]
    [Arguments(NpmPackageDownloader.PublicClientName)]
    public async Task AddNpmScanner_CredentialedClient_DisablesAutoRedirectOnPrimaryHandler(string clientName)
    {
        using var provider = BuildProvider();
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(factory.CreateHandler(clientName));

        await Assert.That(primary.AllowAutoRedirect).IsFalse();
    }

    [Test]
    [Arguments(NpmScannerServiceCollectionExtensions.RegistryClientName)]
    [Arguments(NpmScannerServiceCollectionExtensions.SearchClientName)]
    [Arguments(NpmPackageDownloader.ClientName)]
    [Arguments(NpmPackageDownloader.PublicClientName)]
    public async Task AddNpmScanner_CredentialedClient_InstallsCredentialRedirectHandler(string clientName)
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
            .AddNpmScanner()
            .BuildServiceProvider();

    [Test]
    [Arguments(NpmScannerServiceCollectionExtensions.RegistryClientName, Tenancy.MultiTenant, true)]
    [Arguments(NpmScannerServiceCollectionExtensions.RegistryClientName, Tenancy.SingleTenant, false)]
    [Arguments(NpmScannerServiceCollectionExtensions.SearchClientName, Tenancy.MultiTenant, true)]
    [Arguments(NpmPackageDownloader.ClientName, Tenancy.MultiTenant, true)]
    [Arguments(NpmPackageDownloader.ClientName, Tenancy.SingleTenant, false)]
    [Arguments(NpmPackageDownloader.PublicClientName, Tenancy.MultiTenant, true)]
    [Arguments(NpmPackageDownloader.PublicClientName, Tenancy.SingleTenant, true)]
    [Arguments(NpmScannerServiceCollectionExtensions.SearchClientName, Tenancy.SingleTenant, false)]
    public async Task AddNpmScanner_CredentialedClient_IsScreenedAsUntrustedInput(
        string clientName, Tenancy tenancy, bool expectScreenedAboveTheFloor)
    {
        using var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddTenancy(tenancy)
            .AddNpmScanner()
            .BuildServiceProvider();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(clientName));

        await Assert.That(primary.UseProxy).IsEqualTo(!expectScreenedAboveTheFloor)
            .Because("the registry URL is untrusted input, and only the multi-tenant screening turns the ambient proxy off");
    }
}
