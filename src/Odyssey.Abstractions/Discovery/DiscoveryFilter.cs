using System.Collections.ObjectModel;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Limits a discovery run, and any store query that must match it, to some integrations. Both parts must
/// match. It does not affect which integrations are tracked.
/// </summary>
/// <param name="Ecosystems">Ecosystem keys to include, ignoring case. Empty includes all.</param>
/// <param name="IdentifierPatterns"><c>*</c>/<c>?</c> id globs, any case; any may match. None or blank: all.</param>
public sealed record DiscoveryFilter(IReadOnlyList<string> Ecosystems, params IReadOnlyList<string?>? IdentifierPatterns)
{
    public static DiscoveryFilter None { get; } = new([], []);

    public IReadOnlyList<string> Ecosystems { get; init => field = Copy(value); } = Copy(Ecosystems);

    public IReadOnlyList<string> IdentifierPatterns { get; init => field = Patterns(value); } =
        Patterns(IdentifierPatterns);

    public bool IsUnrestricted => Ecosystems.Count == 0 && IdentifierPatterns.Count == 0;

    /// <summary>
    /// Whether <paramref name="ecosystem"/> is in scope. Lets the engine skip a whole ecosystem before any
    /// name is known.
    /// </summary>
    public bool IncludesEcosystem(string ecosystem)
    {
        ArgumentNullException.ThrowIfNull(ecosystem);
        return Ecosystems.Count == 0
            || Ecosystems.Contains(ecosystem, StringComparer.OrdinalIgnoreCase);
    }

    public bool Matches(string ecosystem, string identifier)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        return IncludesEcosystem(ecosystem)
            && (IdentifierPatterns.Count == 0 || IdentifierPatterns.Any(p => GlobMatcher.IsMatch(p, identifier)));
    }

    /// <summary>Two filters are equal when their lists hold the same items in the same order and case.</summary>
    public bool Equals(DiscoveryFilter? other) =>
        other is not null
        && Ecosystems.SequenceEqual(other.Ecosystems)
        && IdentifierPatterns.SequenceEqual(other.IdentifierPatterns);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Ecosystems.Count);
        foreach (var ecosystem in Ecosystems)
            hash.Add(ecosystem);
        foreach (var pattern in IdentifierPatterns)
            hash.Add(pattern);
        return hash.ToHashCode();
    }

    private static ReadOnlyCollection<string> Copy(IReadOnlyList<string> ecosystems)
    {
        ArgumentNullException.ThrowIfNull(ecosystems);
        return Array.AsReadOnly([.. ecosystems]);
    }

    private static ReadOnlyCollection<string> Patterns(IReadOnlyList<string?>? patterns) =>
        Array.AsReadOnly([.. (patterns ?? []).OfType<string>().Where(p => !string.IsNullOrWhiteSpace(p))]);
}
