using System.Net;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// The result of screening one host. <see cref="Addresses"/> holds the checked addresses to dial when
/// allowed, and is empty otherwise.
/// </summary>
public readonly record struct AddressScreeningVerdict(
    AddressScreeningOutcome Outcome,
    IReadOnlyList<IPAddress> Addresses);
