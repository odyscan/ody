namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>How strictly a client's connections are screened.</summary>
/// <remarks>
/// Every client is screened at least to the floor, since nothing real listens on the addresses it refuses.
/// </remarks>
public enum ScreeningLevel
{
    /// <summary>Refuse every internal address. First, so an unset level is the strictest.</summary>
    PublicOnly,

    /// <summary>Refuse every internal address except those listed in <see cref="InternalScanTargets"/>.</summary>
    PublicOrListed,

    /// <summary>
    /// Refuse only what no install may reach (<see cref="IpAddressExtensions.IsAlwaysRefused"/>). A client at
    /// the floor keeps its proxy, so behind one the proxy's address is screened.
    /// </summary>
    Floor,
}
