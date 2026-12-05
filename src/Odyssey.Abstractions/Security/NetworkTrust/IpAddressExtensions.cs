using System.Net;
using System.Net.Sockets;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Classifies addresses for the guards against requests to internal hosts (SSRF), so every guard shares
/// one definition of "internal".
/// </summary>
internal static class IpAddressExtensions
{
    private static readonly IPNetwork ThisHost = IPNetwork.Parse("0.0.0.0/8");
    private static readonly IPNetwork LinkLocal = IPNetwork.Parse("169.254.0.0/16");
    private static readonly IPNetwork ProtocolAssignments = IPNetwork.Parse("192.0.0.0/24");
    private static readonly IPNetwork Benchmarking = IPNetwork.Parse("198.18.0.0/15");
    private static readonly IPNetwork MulticastAndReserved = IPNetwork.Parse("224.0.0.0/3");

    private static readonly IPNetwork AlibabaMetadata = IPNetwork.Parse("100.100.100.200/32");

    private static readonly IPNetwork Loopback = IPNetwork.Parse("127.0.0.0/8");
    private static readonly IPNetwork Private10 = IPNetwork.Parse("10.0.0.0/8");
    private static readonly IPNetwork Private172 = IPNetwork.Parse("172.16.0.0/12");
    private static readonly IPNetwork Private192 = IPNetwork.Parse("192.168.0.0/16");
    private static readonly IPNetwork CarrierGradeNat = IPNetwork.Parse("100.64.0.0/10");
    private static readonly IPNetwork UniqueLocal = IPNetwork.Parse("fc00::/7");

    private static readonly IPNetwork Unspecified6 = IPNetwork.Parse("::/128");
    private static readonly IPNetwork Multicast6 = IPNetwork.Parse("ff00::/8");
    private static readonly IPNetwork LinkLocal6 = IPNetwork.Parse("fe80::/10");

    private static readonly IPNetwork AwsMetadata = IPNetwork.Parse("fd00:ec2::/32");

    private static readonly IPNetwork Nat64WellKnown = IPNetwork.Parse("64:ff9b::/96");
    private static readonly IPNetwork Nat64LocalUse = IPNetwork.Parse("64:ff9b:1::/48");
    private static readonly IPNetwork SixToFour = IPNetwork.Parse("2002::/16");
    private static readonly IPNetwork Teredo = IPNetwork.Parse("2001::/32");
    private static readonly IPNetwork Ipv4Compatible = IPNetwork.Parse("::/96");

    /// <summary>The ranges an organization can own, and so the only ones a deployment may open.</summary>
    internal static readonly IReadOnlyList<IPNetwork> OwnableRanges = [Private10, Private172, Private192, CarrierGradeNat, UniqueLocal];

    private static readonly IPNetwork[] AlwaysRefusedIpv4Ranges =
        [ThisHost, LinkLocal, ProtocolAssignments, Benchmarking, MulticastAndReserved, AlibabaMetadata];

    private static readonly IPNetwork[] InternalIpv4Ranges = [Private10, Loopback, CarrierGradeNat, Private172, Private192];

    private static readonly IPNetwork[] AlwaysRefusedIpv6Ranges = [Unspecified6, Multicast6, LinkLocal6, AwsMetadata];

    private static readonly int[] LowFourBytes = [12, 13, 14, 15];
    private static readonly int[] SixToFourBytes = [2, 3, 4, 5];

    private static readonly int[][] Nat64LocalUseLayouts =
    [
        [6, 7, 9, 10],
        [7, 9, 10, 11],
        [9, 10, 11, 12],
        LowFourBytes,
    ];

    extension(IPAddress address)
    {
        /// <summary>
        /// Whether a request driven by untrusted input must not reach the address: loopback, unspecified, private,
        /// carrier-grade NAT, link-local, unique-local, reserved and non-unicast ranges, also inside an IPv6 encoding
        /// of an IPv4 address (behind NAT64 <c>64:ff9b::a9fe:a9fe</c> reaches <c>169.254.169.254</c>). <c>0.0.0.0</c>
        /// and <c>::</c> count, since they reach the local host on Linux and macOS.
        /// </summary>
        public bool IsInternalAddress()
        {
            ArgumentNullException.ThrowIfNull(address);

            var ip = address.Unwrapped();

            if (IPAddress.IsLoopback(ip))
                return true;

            if (ip.AddressFamily == AddressFamily.InterNetwork)
                return IsInternalIpv4(ip);

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                return IsAlwaysRefusedIpv6(ip)
                    || UniqueLocal.Contains(ip)
                    || AnyEmbeddedIpv4(ip, IsInternalIpv4);
            }

            return false;
        }

        /// <summary>
        /// Whether no deployment may reach the address, whoever named the host: link-local (cloud metadata),
        /// unspecified, multicast, reserved, protocol assignments and benchmarking, and their IPv6 encodings. Narrower
        /// than <see cref="IsInternalAddress"/>, since loopback and private ranges hold real local and on-prem
        /// registries.
        /// </summary>
        public bool IsAlwaysRefused()
        {
            ArgumentNullException.ThrowIfNull(address);

            var ip = address.Unwrapped();

            if (IPAddress.IsLoopback(ip))
                return false;

            if (ip.AddressFamily == AddressFamily.InterNetwork)
                return IsAlwaysRefusedIpv4(ip);

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                return IsAlwaysRefusedIpv6(ip) || AnyEmbeddedIpv4(ip, IsAlwaysRefusedIpv4);

            return false;
        }

        /// <summary>The address to classify: an IPv4-mapped IPv6 address becomes the IPv4 it wraps.</summary>
        internal IPAddress Unwrapped() => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    private static bool IsAlwaysRefusedIpv4(IPAddress ip) => InAny(AlwaysRefusedIpv4Ranges, ip);

    private static bool IsInternalIpv4(IPAddress ip) => IsAlwaysRefusedIpv4(ip) || InAny(InternalIpv4Ranges, ip);

    private static bool IsAlwaysRefusedIpv6(IPAddress ip) => InAny(AlwaysRefusedIpv6Ranges, ip);

    private static bool InAny(IPNetwork[] ranges, IPAddress ip) => ranges.Any(range => range.Contains(ip));

    /// <summary>
    /// Whether any IPv4 address this IPv6 address may carry (NAT64, 6to4, Teredo, IPv4-compatible) satisfies
    /// <paramref name="refuses"/>. Any, because the NAT64 local-use range does not fix where the address sits.
    /// </summary>
    private static bool AnyEmbeddedIpv4(IPAddress ip, Func<IPAddress, bool> refuses)
    {
        var bytes = ip.GetAddressBytes();

        if (Nat64WellKnown.Contains(ip))
            return refuses(Ipv4At(bytes, LowFourBytes));

        if (Nat64LocalUse.Contains(ip))
            return Nat64LocalUseLayouts.Any(offsets => refuses(Ipv4At(bytes, offsets)));

        if (SixToFour.Contains(ip))
            return refuses(Ipv4At(bytes, SixToFourBytes));

        if (Teredo.Contains(ip))
            return refuses(new IPAddress([(byte)~bytes[12], (byte)~bytes[13], (byte)~bytes[14], (byte)~bytes[15]]));

        if (Ipv4Compatible.Contains(ip))
            return refuses(Ipv4At(bytes, LowFourBytes));

        return false;
    }

    private static IPAddress Ipv4At(byte[] bytes, int[] offsets) =>
        new([bytes[offsets[0]], bytes[offsets[1]], bytes[offsets[2]], bytes[offsets[3]]]);
}
