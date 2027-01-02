using System.Net;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// The internal ranges an operator declared their registries are on, so an on-prem install reaches its own Nexus
/// without turning screening off. Opens an address only at <see cref="ScreeningLevel.PublicOrListed"/>; a feed-named
/// host is screened at <see cref="ScreeningLevel.PublicOnly"/>, where the list changes nothing.
/// </summary>
public sealed class InternalScanTargets : IInternalScanTargetsSource
{
    /// <summary>Nothing listed, so every internal address is refused.</summary>
    public static readonly InternalScanTargets None = new([]);

    private static readonly IReadOnlyList<IPNetwork> Listable = IpAddressExtensions.OwnableRanges;

    private readonly IReadOnlyList<IPNetwork> _ranges;

    private InternalScanTargets(IReadOnlyList<IPNetwork> ranges) => _ranges = ranges;

    private const int HostBitsOfAWideRange = 8;

    public int Count => _ranges.Count;

    InternalScanTargets IInternalScanTargetsSource.Current => this;

    /// <summary>The listed ranges as written.</summary>
    public IReadOnlyList<IPNetwork> Ranges => _ranges;

    /// <summary>Entries opening more than 256 addresses, which a host should call out.</summary>
    public IEnumerable<IPNetwork> WideRanges =>
        _ranges.Where(range => AddressBits(range) - range.PrefixLength > HostBitsOfAWideRange);

    /// <exception cref="ArgumentException">An entry has a <see cref="ProblemWith"/>.</exception>
    public static InternalScanTargets Parse(IEnumerable<string>? entries)
    {
        var listed = entries?.ToList() ?? [];
        if (listed.Select(ProblemWith).FirstOrDefault(problem => problem is not null) is { } first)
            throw new ArgumentException(first, nameof(entries));

        return listed.Count == 0 ? None : new InternalScanTargets([.. listed.Select(entry => IPNetwork.Parse(entry))]);
    }

    /// <summary>
    /// Why <paramref name="entry"/> can't be listed and how to fix it, for a user to read. Null when it is a CIDR
    /// range inside a range an organization can own.
    /// </summary>
    public static string? ProblemWith(string? entry)
    {
        if (entry is null || !IPNetwork.TryParse(entry, out var range))
            return $"'{entry}' is not a CIDR range. Write an address and a prefix, for example 10.20.0.5/32.";

        if (!Listable.Any(listable => listable.Contains(range.BaseAddress) && range.PrefixLength >= listable.PrefixLength))
            return $"'{entry}' is not a private range. Use one inside {string.Join(", ", Listable)}.";

        return SetsBitsBelowPrefix(range, entry)
            ? $"'{entry}' has bits set past its prefix, so it would open all of {range}. "
                + $"Write {range} for the whole range, or /{AddressBits(range)} for one host."
            : null;
    }

    private static int AddressBits(IPNetwork range) => range.BaseAddress.GetAddressBytes().Length * 8;

    private static bool SetsBitsBelowPrefix(IPNetwork range, string entry) =>
        !range.BaseAddress.Equals(IPAddress.Parse(entry.AsSpan(..entry.LastIndexOf('/'))));

    /// <summary>Whether <paramref name="address"/> falls in a listed range.</summary>
    /// <remarks>
    /// Also matches the IPv4-mapped form, but not NAT64 or Teredo: here, not unwrapping refuses an address.
    /// </remarks>
    public bool Contains(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        var ip = address.Unwrapped();
        return _ranges.Any(range => range.Contains(ip));
    }
}
