using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions;

/// <summary>
/// The registered ecosystems' facts, by ecosystem key. An ecosystem nothing registered has no public registry
/// and no OSV index.
/// </summary>
public sealed class Ecosystems(IEnumerable<IEcosystem> ecosystems)
{
    private readonly IReadOnlyDictionary<string, IEcosystem> _byKey = ecosystems.ByEcosystem();

    /// <summary>The facts the engine of <paramref name="ecosystem"/> registered.</summary>
    /// <exception cref="InvalidOperationException">No engine registered <paramref name="ecosystem"/>.</exception>
    public IEcosystem Get(string ecosystem) =>
        _byKey.GetValueOrDefault(ecosystem)
        ?? throw new InvalidOperationException($"No engine registered ecosystem '{ecosystem}'.");

    /// <summary>
    /// True when <paramref name="sourceUrl"/> is an <c>https</c> URL on a subdomain of
    /// <paramref name="ecosystem"/>'s public registry, as <see cref="EcosystemExtensions"/> decides.
    /// </summary>
    public bool IsPublicFeed(string ecosystem, string sourceUrl) =>
        _byKey.TryGetValue(ecosystem, out var facts) && facts.IsPublicFeed(sourceUrl);

    /// <summary>
    /// The comparer that decides whether two spellings of an <paramref name="ecosystem"/> version are the
    /// same version. Exact for an ecosystem nothing registered.
    /// </summary>
    public StringComparer VersionComparer(string ecosystem) =>
        _byKey.GetValueOrDefault(ecosystem)?.VersionComparer ?? StringComparer.Ordinal;

    /// <summary>
    /// The comparer that decides whether two spellings of an <paramref name="ecosystem"/> identifier name the
    /// same package. Exact for an ecosystem nothing registered.
    /// </summary>
    public StringComparer IdentifierComparer(string ecosystem) =>
        _byKey.GetValueOrDefault(ecosystem)?.IdentifierComparer ?? StringComparer.Ordinal;

    /// <summary>One version of a package, compared by <paramref name="ecosystem"/>'s rule for its names.</summary>
    public PackageVersion VersionOf(string ecosystem, string identifier, string version) =>
        new(ecosystem, identifier, version, IdentifierComparer(ecosystem));

    /// <summary>The keys of the ecosystems OSV indexes.</summary>
    public IReadOnlyCollection<string> OsvIndexed { get; } =
        [.. ecosystems.Where(facts => facts.OsvName is not null).Select(facts => facts.Ecosystem)];

    public bool IsOsvIndexed(string ecosystem) =>
        _byKey.TryGetValue(ecosystem, out var facts) && facts.OsvName is not null;

    /// <summary>The name OSV indexes <paramref name="ecosystem"/> under.</summary>
    /// <exception cref="InvalidOperationException">OSV does not index <paramref name="ecosystem"/>.</exception>
    public string OsvName(string ecosystem) =>
        _byKey.GetValueOrDefault(ecosystem)?.OsvName
        ?? throw new InvalidOperationException($"OSV does not index ecosystem '{ecosystem}'.");

    /// <summary>Whether OSV may be asked about a package: an OSV-indexed ecosystem on its public feed.</summary>
    /// <remarks>
    /// Both halves matter. Asking about an ecosystem OSV does not index returns no findings, which would
    /// report a package as checked when nothing checked it.
    /// </remarks>
    public bool IsOsvEligible(string ecosystem, string feedUrl) =>
        IsOsvIndexed(ecosystem) && IsPublicFeed(ecosystem, feedUrl);
}
