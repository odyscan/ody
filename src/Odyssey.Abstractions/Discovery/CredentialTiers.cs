namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One ecosystem's credential config split by whose it is, in whatever shape the ecosystem looks feeds up in.
/// </summary>
/// <param name="OutOfRepo">The developer's own config: above the trust root, or the user-level layer.</param>
/// <param name="InRepo">The scanned repository's config, which may route but never vouch for a host.</param>
/// <param name="HostsNamedOutOfRepo">The hosts the developer's own config names, which the gate trusts.</param>
public sealed record CredentialTiers<TTier>(TTier OutOfRepo, TTier InRepo, IReadOnlySet<string> HostsNamedOutOfRepo);
