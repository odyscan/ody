using System.Net;
using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

public sealed class IpAddressExtensionsTests
{
    [Test]
    [Arguments("127.0.0.1")]
    [Arguments("10.0.0.1")]
    [Arguments("10.255.255.255")]
    [Arguments("172.16.0.1")]
    [Arguments("172.31.255.255")]
    [Arguments("192.168.1.1")]
    [Arguments("169.254.169.254")]
    [Arguments("0.0.0.0")]
    [Arguments("0.1.2.3")]
    [Arguments("100.64.0.1")]
    [Arguments("100.127.255.255")]
    [Arguments("::1")]
    [Arguments("::")]
    [Arguments("fc00::1")]
    [Arguments("fd12:3456::1")]
    [Arguments("fe80::1")]
    public async Task IsInternalAddress_PrivateOrLoopbackOrLinkLocal_ReturnsTrue(string ip)
    {
        await Assert.That(IPAddress.Parse(ip).IsInternalAddress()).IsTrue();
    }

    [Test]
    [Arguments("8.8.8.8")]
    [Arguments("1.1.1.1")]
    [Arguments("172.15.0.1")]
    [Arguments("172.32.0.1")]
    [Arguments("192.167.0.1")]
    [Arguments("100.63.255.255")]
    [Arguments("100.128.0.1")]
    [Arguments("2606:4700:4700::1111")]
    public async Task IsInternalAddress_PublicAddress_ReturnsFalse(string ip)
    {
        await Assert.That(IPAddress.Parse(ip).IsInternalAddress()).IsFalse();
    }

    [Test]
    public async Task IsInternalAddress_Ipv4MappedLinkLocal_IsUnwrappedAndBlocked()
    {
        var mapped = IPAddress.Parse("169.254.169.254").MapToIPv6();

        await Assert.That(mapped.IsIPv4MappedToIPv6).IsTrue();
        await Assert.That(mapped.IsInternalAddress()).IsTrue();
    }

    [Test]
    public async Task IsInternalAddress_Ipv4MappedPublic_ReturnsFalse()
    {
        var mapped = IPAddress.Parse("8.8.8.8").MapToIPv6();

        await Assert.That(mapped.IsInternalAddress()).IsFalse();
    }

    [Test]
    [Arguments("64:ff9b::a9fe:a9fe", "169.254.169.254")]
    [Arguments("64:ff9b::7f00:1", "127.0.0.1")]
    [Arguments("64:ff9b:1::a9fe:a9fe", "169.254.169.254")]
    [Arguments("::7f00:1", "127.0.0.1")]
    [Arguments("::a9fe:a9fe", "169.254.169.254")]
    [Arguments("2002:7f00:0001::", "127.0.0.1")]
    [Arguments("2002:a9fe:a9fe::", "169.254.169.254")]
    public async Task IsInternalAddress_InternalIpv4EmbeddedInIpv6_IsUnwrappedAndBlocked(string ip, string carried)
    {
        await Assert.That(IPAddress.Parse(ip).IsInternalAddress()).IsTrue()
            .Because($"it carries {carried}, which a tunnel or translator in the path reaches");
    }

    [Test]
    [Arguments("64:ff9b::808:808")]
    [Arguments("2002:808:808::")]
    public async Task IsInternalAddress_PublicIpv4EmbeddedInIpv6_ReturnsFalse(string ip)
    {
        await Assert.That(IPAddress.Parse(ip).IsInternalAddress()).IsFalse()
            .Because("it carries 8.8.8.8, and over-blocking it would stop all scanning behind NAT64");
    }

    [Test]
    public async Task IsInternalAddress_TeredoWrappingAnInternalClient_IsBlocked()
    {
        await Assert.That(IPAddress.Parse("2001::5601:5601").IsInternalAddress()).IsTrue()
            .Because("Teredo stores 169.254.169.254 with every bit flipped, as 86.1.86.1");
    }

    [Test]
    [Arguments("192.0.0.1")]
    [Arguments("198.18.0.1")]
    [Arguments("198.19.255.255")]
    [Arguments("224.0.0.1")]
    [Arguments("239.255.255.255")]
    [Arguments("240.0.0.1")]
    [Arguments("255.255.255.255")]
    public async Task IsInternalAddress_ReservedOrNonUnicastIpv4_ReturnsTrue(string ip)
    {
        await Assert.That(IPAddress.Parse(ip).IsInternalAddress()).IsTrue();
    }

    [Test]
    [Arguments("192.0.1.1")]
    [Arguments("198.17.255.255")]
    [Arguments("198.20.0.1")]
    [Arguments("223.255.255.255")]
    public async Task IsInternalAddress_AdjacentToReservedIpv4_ReturnsFalse(string ip)
    {
        await Assert.That(IPAddress.Parse(ip).IsInternalAddress()).IsFalse();
    }
}
