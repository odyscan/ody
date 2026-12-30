namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One version of a package. Two are equal when <paramref name="IdentifierComparer"/>, the ecosystem's rule for its
/// names, says the identifiers are the same package; the ecosystem and version ignore letter case.
/// </summary>
public sealed record PackageVersion(
    string Ecosystem,
    string Identifier,
    string Version,
    StringComparer IdentifierComparer)
{
    private static readonly StringComparer AnyCase = StringComparer.OrdinalIgnoreCase;

    public bool Equals(PackageVersion? other) =>
        other is not null
        && IdentifierComparer.Equals(other.IdentifierComparer)
        && AnyCase.Equals(Ecosystem, other.Ecosystem)
        && IdentifierComparer.Equals(Identifier, other.Identifier)
        && AnyCase.Equals(Version, other.Version);

    public override int GetHashCode() =>
        HashCode.Combine(
            AnyCase.GetHashCode(Ecosystem),
            IdentifierComparer.GetHashCode(Identifier),
            AnyCase.GetHashCode(Version));
}
