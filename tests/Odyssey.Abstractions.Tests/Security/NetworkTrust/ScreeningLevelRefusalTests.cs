using System.Net;
using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

public sealed class ScreeningLevelRefusalTests
{
    private static readonly InternalScanTargets Listed =
        InternalScanTargets.Parse(["10.20.0.0/16", "100.64.0.0/10", "fc00::/7"]);

    [Test]
    [Arguments(ScreeningLevel.PublicOnly, "100.100.100.200")]
    [Arguments(ScreeningLevel.PublicOrListed, "100.100.100.200")]
    [Arguments(ScreeningLevel.Floor, "100.100.100.200")]
    [Arguments(ScreeningLevel.PublicOrListed, "fd00:ec2::254")]
    [Arguments(ScreeningLevel.Floor, "169.254.169.254")]
    public async Task AnAddressNoDeploymentMayReach_IsRefusedAtEveryLevel(ScreeningLevel level, string address)
    {
        await Assert.That(level.Refuses(IPAddress.Parse(address), Listed)).IsTrue()
            .Because("the metadata addresses sit in ranges listed whole, but the floor comes first");
    }

    [Test]
    [Arguments("10.20.0.5")]
    [Arguments("::ffff:10.20.0.5")]
    [Arguments("fd12:3456::1")]
    public async Task AtPublicOrListed_AListedAddress_IsAllowed(string address)
    {
        await Assert.That(ScreeningLevel.PublicOrListed.Refuses(IPAddress.Parse(address), Listed)).IsFalse();
    }

    [Test]
    [Arguments("10.21.0.5")]
    [Arguments("192.168.1.1")]
    [Arguments("127.0.0.1")]
    public async Task AtPublicOrListed_AnUnlistedInternalAddress_IsRefused(string address)
    {
        await Assert.That(ScreeningLevel.PublicOrListed.Refuses(IPAddress.Parse(address), Listed)).IsTrue();
    }

    [Test]
    public async Task AtPublicOnly_AListedAddress_IsStillRefused()
    {
        await Assert.That(ScreeningLevel.PublicOnly.Refuses(IPAddress.Parse("10.20.0.5"), Listed)).IsTrue();
    }

    [Test]
    public async Task ALevelOutsideTheEnum_ScreensFully()
    {
        await Assert.That(((ScreeningLevel)99).Refuses(IPAddress.Parse("10.20.0.5"), Listed)).IsTrue();
    }

    [Test]
    [Arguments(ScreeningLevel.Floor, "10.20.0.5")]
    [Arguments(ScreeningLevel.Floor, "127.0.0.1")]
    [Arguments(ScreeningLevel.PublicOnly, "8.8.8.8")]
    [Arguments(ScreeningLevel.PublicOrListed, "8.8.8.8")]
    public async Task ReachableAddresses_AreAllowed(ScreeningLevel level, string address)
    {
        await Assert.That(level.Refuses(IPAddress.Parse(address), Listed)).IsFalse();
    }

    [Test]
    public async Task WithNothingListed_PublicOrListedRefusesEveryInternalAddress()
    {
        await Assert.That(
                ScreeningLevel.PublicOrListed.Refuses(IPAddress.Parse("10.20.0.5"), InternalScanTargets.None))
            .IsTrue();
    }
}
