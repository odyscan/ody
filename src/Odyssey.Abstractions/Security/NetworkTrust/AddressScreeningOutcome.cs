namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// What screening concluded about a host. <see cref="Blocked"/> and <see cref="ResolutionFailed"/> both stop
/// the connection, but only <see cref="Blocked"/> is final; a failed lookup is worth retrying.
/// </summary>
public enum AddressScreeningOutcome
{
    /// <summary>Every address the host resolved to passed.</summary>
    Allowed,

    /// <summary>The host resolved to no address, or to a refused one.</summary>
    Blocked,

    /// <summary>The lookup failed, so the host was never classified.</summary>
    ResolutionFailed
}
