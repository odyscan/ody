using System.Net;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// The internal ranges an operator declared their registries are on, so an on-prem install reaches its own Nexus
/// without turning screening off. Read only at <see cref="ScreeningLevel.PublicOrListed"/>; a feed-named host is
/// screened at <see cref="ScreeningLevel.PublicOnly"/>, which never reads it.
/// </summary>
public sealed class InternalScanTargets
{
    public const string ConfigurationKey = "Odyssey:InternalScanTargets";

    /// <summary>Nothing listed, so every internal address is refused.</summary>
    public static readonly InternalScanTargets None = new([]);

    private static readonly IReadOnlyList<IPNetwork> Listable = IpAddressExtensions.OwnableRanges;

    private readonly IReadOnlyList<IPNetwork> _ranges;

    private InternalScanTargets(IReadOnlyList<IPNetwork> ranges) => _ranges = ranges;

    private const int NarrowestWideningPrefix = 24;

    public int Count => _ranges.Count;

    /// <summary>The listed ranges as written, reported at startup.</summary>
    public IReadOnlyList<IPNetwork> Ranges => _ranges;

    /// <summary>Entries opening more than a /24, which startup calls out.</summary>
    public IEnumerable<IPNetwork> WideRanges =>
        _ranges.Where(range => range.PrefixLength < NarrowestWideningPrefix);

    /// <summary>Reads the entries, refusing anything but a CIDR range inside a range an organization can own.</summary>
    /// <exception cref="ArgumentException">
    /// An entry is not such a range. Thrown at startup, so a typo names itself instead of changing what is open.
    /// </exception>
    public static InternalScanTargets Parse(IEnumerable<string>? entries)
    {
        if (entries is null)
            return None;

        var ranges = new List<IPNetwork>();

        foreach (var entry in entries)
        {
            if (!IPNetwork.TryParse(entry, out var range))
            {
                throw new ArgumentException(
                    $"{ConfigurationKey} entry '{entry}' is not a CIDR range, for example 10.20.0.5/32.",
                    nameof(entries));
            }

            if (SetsBitsBelowPrefix(range, entry))
            {
                throw new ArgumentException(
                    $"{ConfigurationKey} entry '{entry}' has bits set past its prefix, so it would quietly " +
                    $"widen to {range}. Write {range} for the whole range, or a /32 for one host.",
                    nameof(entries));
            }

            if (!Listable.Any(listable => listable.Contains(range.BaseAddress)
                    && range.PrefixLength >= listable.PrefixLength))
            {
                throw new ArgumentException(
                    $"{ConfigurationKey} entry '{entry}' is outside the ranges an organization can own " +
                    $"({string.Join(", ", Listable)}).",
                    nameof(entries));
            }

            ranges.Add(range);
        }

        return ranges.Count == 0 ? None : new InternalScanTargets(ranges);
    }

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
