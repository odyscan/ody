using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

/// <summary>
/// Pins the screening table, where a wrong answer is silent either way: an open hole, or an install that
/// cannot reach its own feeds.
/// </summary>
public sealed class TenancyScreeningTests
{
    [Test]
    [Arguments(HostNamedBy.Operator, Tenancy.MultiTenant, ScreeningLevel.Floor)]
    [Arguments(HostNamedBy.Operator, Tenancy.SingleTenant, ScreeningLevel.Floor)]
    [Arguments(HostNamedBy.Tenant, Tenancy.MultiTenant, ScreeningLevel.PublicOrListed)]
    [Arguments(HostNamedBy.Tenant, Tenancy.SingleTenant, ScreeningLevel.Floor)]
    [Arguments(HostNamedBy.Feed, Tenancy.MultiTenant, ScreeningLevel.PublicOnly)]
    [Arguments(HostNamedBy.Feed, Tenancy.SingleTenant, ScreeningLevel.PublicOnly)]
    public async Task ScreeningUnder_DerivesScreeningFromProvenanceAndTenancy(
        HostNamedBy namedBy, Tenancy tenancy, ScreeningLevel expected)
    {
        await Assert.That(namedBy.ScreeningUnder(tenancy)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(HostNamedBy.Operator, Tenancy.MultiTenant, false)]
    [Arguments(HostNamedBy.Tenant, Tenancy.MultiTenant, true)]
    [Arguments(HostNamedBy.Tenant, Tenancy.SingleTenant, false)]
    [Arguments(HostNamedBy.Feed, Tenancy.SingleTenant, true)]
    public async Task TheSeam_ScreensFullyOnlyWhenTheDerivationSaysSo(
        HostNamedBy namedBy, Tenancy tenancy, bool expectFullyScreened)
    {
        using var provider = Provider(namedBy, tenancy);

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(ClientName));

        await Assert.That(primary.UseProxy).IsEqualTo(!expectFullyScreened)
            .Because("the level shows in the handler's proxy setting: only a floor client keeps its proxy");
    }

    [Test]
    public async Task TenancyUnregistered_ScreensATenantNamedHost()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddHttpClient(ClientName).AddCredentialSafeRedirects(namedBy: HostNamedBy.Tenant);
        using var provider = services.BuildServiceProvider();

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(ClientName));

        await Assert.That(primary.UseProxy).IsFalse();
    }

    [Test]
    [Arguments(2)]
    [Arguments(-1)]
    public async Task TenancyOutsideTheEnum_ScreensATenantNamedHost(int undefined)
    {
        await Assert
            .That(HostNamedBy.Tenant.ScreeningUnder((Tenancy)undefined))
            .IsEqualTo(ScreeningLevel.PublicOnly);
    }

    [Test]
    public async Task TenancyOutsideTheEnum_IsRefusedAtRegistration()
    {
        await Assert
            .That(() => new ServiceCollection().AddTenancy((Tenancy)2))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ConflictingTenancyRegistrations_Throw()
    {
        var services = new ServiceCollection().AddTenancy(Tenancy.MultiTenant);

        await Assert
            .That(() => services.AddTenancy(Tenancy.SingleTenant))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task AgreeingTenancyRegistrations_Compose()
    {
        using var provider = new ServiceCollection()
            .AddTenancy(Tenancy.SingleTenant)
            .AddTenancy(Tenancy.SingleTenant)
            .BuildServiceProvider();

        await Assert.That(provider.ResolveTenancy()).IsEqualTo(Tenancy.SingleTenant)
            .Because("a cast can pass an undefined value, which must not read as \"not multi-tenant\"");
    }

    private const string ClientName = "tenancy-tests";

    private static ServiceProvider Provider(HostNamedBy namedBy, Tenancy tenancy)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddTenancy(tenancy);

        services.AddHttpClient(ClientName).AddCredentialSafeRedirects(namedBy);

        return services.BuildServiceProvider();
    }
}
