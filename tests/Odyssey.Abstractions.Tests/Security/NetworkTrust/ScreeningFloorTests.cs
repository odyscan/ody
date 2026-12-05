using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

/// <summary>
/// Pins the addresses refused whatever the install says. Widening the set breaks local or on-prem
/// registries; narrowing it reopens the metadata endpoint.
/// </summary>
public sealed class ScreeningFloorTests
{
    private const string ClientName = "floor-tests";

    [Test]
    [Arguments("169.254.169.254", "it is the cloud metadata address")]
    [Arguments("169.254.0.1")]
    [Arguments("fe80::1")]
    [Arguments("0.0.0.0")]
    [Arguments("0.1.2.3")]
    [Arguments("::")]
    [Arguments("224.0.0.1")]
    [Arguments("240.0.0.1")]
    [Arguments("192.0.0.1")]
    [Arguments("198.18.0.1")]
    [Arguments("ff02::1")]
    [Arguments("ff00::")]
    [Arguments("fd00:ec2::254", "it is AWS's metadata address")]
    [Arguments("100.100.100.200", "it is Alibaba Cloud's metadata address")]
    public async Task AddressesNoDeploymentMayReach_AreAlwaysRefused(string address, string because = "")
    {
        await Assert.That(IPAddress.Parse(address).IsAlwaysRefused()).IsTrue().Because(because);
    }

    [Test]
    [Arguments("192.0.1.1")]
    [Arguments("198.17.255.255")]
    [Arguments("198.20.0.1")]
    [Arguments("223.255.255.255")]
    [Arguments("1.0.0.1")]
    [Arguments("169.253.0.1")]
    [Arguments("fd00:ec3::254")]
    [Arguments("100.100.100.201")]
    public async Task AddressesJustOutsideTheRefusedRanges_StayReachable(string address)
    {
        await Assert.That(IPAddress.Parse(address).IsAlwaysRefused()).IsFalse()
            .Because("each address sits one step outside the edge of a refused range");
    }

    [Test]
    [Arguments("127.0.0.1")]
    [Arguments("::1")]
    [Arguments("10.0.0.5")]
    [Arguments("172.16.0.5")]
    [Arguments("192.168.1.5")]
    [Arguments("100.64.0.1")]
    [Arguments("fc00::1")]
    [Arguments("8.8.8.8")]
    public async Task AddressesADeploymentMayLegitimatelyReach_AreNotAlwaysRefused(string address)
    {
        await Assert.That(IPAddress.Parse(address).IsAlwaysRefused()).IsFalse()
            .Because("local and on-prem registries live here, so the floor is narrower than IsInternalAddress");
    }

    [Test]
    [Arguments("64:ff9b::a9fe:a9fe", true, "NAT64 carries 169.254.169.254")]
    [Arguments("2002:a9fe:a9fe::", true, "6to4 carries 169.254.169.254")]
    [Arguments("::169.254.169.254", true, "the IPv4-compatible form carries 169.254.169.254")]
    [Arguments("::ffff:169.254.169.254", true, "the IPv4-mapped form carries 169.254.169.254")]
    [Arguments("2001::5601:5601", true, "Teredo carries 169.254.169.254 with every bit flipped")]
    [Arguments("2001::9b9b:9b37", true, "Teredo carries 100.100.100.200 with every bit flipped")]
    [Arguments("64:ff9b::7f00:1", false, "the 127.0.0.1 it carries is one a deployment may reach")]
    [Arguments("::ffff:10.0.0.5", false, "the 10.0.0.5 it carries is one a deployment may reach")]
    public async Task IsAlwaysRefused_ReadsTheIpv6SpellingsOfAnIpv4Address(string address, bool refused, string because)
    {
        await Assert.That(IPAddress.Parse(address).IsAlwaysRefused()).IsEqualTo(refused).Because(because);
    }

    [Test]
    [Arguments("64:ff9b:1:a9fe:a9:fe00:808:808", true, "169.254.169.254 under a /48, with 8.8.8.8 last")]
    [Arguments("64:ff9b:1:a9fe:a9fe::", true, "an address in 169.254.0.0/16 under a /48")]
    [Arguments("64:ff9b:1::a9fe:a9fe", true, "169.254.169.254 under a /96")]
    [Arguments("64:ff9b:1:808:8:808:808:808", false, "8.8.8.8 at every position")]
    public async Task IsAlwaysRefused_RefusesEveryNat64PositionTheLocalUsePrefixMayCarry(string address, bool refused, string carried)
    {
        await Assert.That(IPAddress.Parse(address).IsAlwaysRefused()).IsEqualTo(refused)
            .Because($"where the IPv4 address sits depends on the translator's prefix length; it carries {carried}");
    }

    [Test]
    [Arguments("169.254.169.254", ScreeningLevel.Floor, AddressScreeningOutcome.Blocked)]
    [Arguments("0.0.0.0", ScreeningLevel.Floor, AddressScreeningOutcome.Blocked)]
    [Arguments("127.0.0.1", ScreeningLevel.Floor, AddressScreeningOutcome.Allowed)]
    [Arguments("10.0.0.5", ScreeningLevel.Floor, AddressScreeningOutcome.Allowed)]
    [Arguments("8.8.8.8", ScreeningLevel.Floor, AddressScreeningOutcome.Allowed)]
    [Arguments("169.254.169.254", ScreeningLevel.PublicOnly, AddressScreeningOutcome.Blocked)]
    [Arguments("127.0.0.1", ScreeningLevel.PublicOnly, AddressScreeningOutcome.Blocked)]
    [Arguments("10.0.0.5", ScreeningLevel.PublicOnly, AddressScreeningOutcome.Blocked)]
    [Arguments("8.8.8.8", ScreeningLevel.PublicOnly, AddressScreeningOutcome.Allowed)]
    public async Task ScreenAsync_ScreensToTheLevelItIsGiven(
        string host, ScreeningLevel level, AddressScreeningOutcome expected)
    {
        var guard = new PublicAddressGuard(NullLogger<PublicAddressGuard>.Instance, TimeProvider.System);

        var verdict = await guard.ScreenAsync(host, level, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(expected);
    }

    [Test]
    public async Task ScreeningLevel_Unset_IsTheStrictestOne()
    {
        await Assert.That(default(ScreeningLevel)).IsEqualTo(ScreeningLevel.PublicOnly);
    }

    [Test]
    [Arguments("10.0.0.5")]
    [Arguments("127.0.0.1")]
    public async Task ScreenAsync_AScreeningLevelOutsideTheEnum_ScreensFully(string host)
    {
        var guard = new PublicAddressGuard(NullLogger<PublicAddressGuard>.Instance, TimeProvider.System);

        var verdict = await guard.ScreenAsync(host, (ScreeningLevel)7, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked);
    }

    [Test]
    [Arguments("169.254.169.254")]
    [Arguments("fd00:ec2::254")]
    [Arguments("64:ff9b:1:a9fe:a9:fe00:808:808")]
    public async Task ScreenAsync_ADnsNameResolvingToAFloorAddress_IsRefused(string resolvesTo)
    {
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Parse(resolvesTo)]));

        var verdict = await guard.ScreenAsync(
            "metadata.example.com", ScreeningLevel.Floor, CancellationToken.None);

        await Assert.That(verdict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked);
    }

    [Test]
    public async Task ScreenAsync_TwoLevels_ShareOneLookupAndStillReachDifferentVerdicts()
    {
        var lookups = 0;
        var guard = new PublicAddressGuard(
            NullLogger<PublicAddressGuard>.Instance, TimeProvider.System,
            resolver: (_, _) =>
            {
                lookups++;
                return Task.FromResult<IPAddress[]>([IPAddress.Parse("10.0.0.5")]);
            });

        var floor = await guard.ScreenAsync("nexus.example.com", ScreeningLevel.Floor, CancellationToken.None);
        var strict = await guard.ScreenAsync(
            "nexus.example.com", ScreeningLevel.PublicOnly, CancellationToken.None);

        await Assert.That(lookups).IsEqualTo(1);
        await Assert.That(floor.Outcome).IsEqualTo(AddressScreeningOutcome.Allowed);
        await Assert.That(strict.Outcome).IsEqualTo(AddressScreeningOutcome.Blocked)
            .Because("a cached verdict would let a floor client's answer pass a private address to a strict one");
    }

    [Test]
    [Arguments(HostNamedBy.Operator, Tenancy.SingleTenant)]
    [Arguments(HostNamedBy.Operator, Tenancy.MultiTenant)]
    [Arguments(HostNamedBy.Tenant, Tenancy.SingleTenant)]
    [Arguments(HostNamedBy.Feed, Tenancy.SingleTenant)]
    public async Task AddCredentialSafeRedirects_EverySeamClient_IsScreenedAtLeastToTheFloor(HostNamedBy namedBy, Tenancy tenancy)
    {
        using var provider = Provider(namedBy, tenancy);

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(ClientName));

        await Assert.That(primary.ConnectCallback is not null).IsTrue();
    }

    [Test]
    [Arguments(HostNamedBy.Operator, Tenancy.MultiTenant, true)]
    [Arguments(HostNamedBy.Tenant, Tenancy.SingleTenant, true)]
    [Arguments(HostNamedBy.Tenant, Tenancy.MultiTenant, false)]
    [Arguments(HostNamedBy.Feed, Tenancy.SingleTenant, false)]
    public async Task AddCredentialSafeRedirects_OnlyAFullyScreenedClient_GivesUpItsProxy(
        HostNamedBy namedBy, Tenancy tenancy, bool keepsProxy)
    {
        using var provider = Provider(namedBy, tenancy);

        var primary = HttpMessageHandlerChain.ResolvePrimaryHandler(
            provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(ClientName));

        await Assert.That(primary.UseProxy).IsEqualTo(keepsProxy)
            .Because("a floor client keeps its proxy, since corporate installs reach public registries through one");
    }

    [Test]
    public async Task AddCredentialSafeRedirects_AnUnscreenedClient_StillRefusesAFloorAddressOverTheWire()
    {
        using var provider = Provider(HostNamedBy.Operator, Tenancy.SingleTenant);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        var refusal = await Record(() => client.GetAsync(new Uri("http://0.0.0.0:1/"), CancellationToken.None));

        await Assert.That(refusal?.IsPublicAddressRefusal() ?? false).IsTrue()
            .Because("a floor that failed to refuse 0.0.0.0 would hit a connection error instead");
    }

    private static async Task<Exception?> Record(Func<Task> act)
    {
        try
        {
            await act();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static ServiceProvider Provider(HostNamedBy namedBy, Tenancy tenancy)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddTenancy(tenancy);

        services.AddHttpClient(ClientName).AddCredentialSafeRedirects(namedBy: namedBy);

        return services.BuildServiceProvider();
    }
}
