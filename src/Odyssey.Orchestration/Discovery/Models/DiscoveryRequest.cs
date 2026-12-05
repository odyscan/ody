using Odyssey.Abstractions.Discovery;

namespace Odyssey.Orchestration.Discovery.Models;

/// <remarks>
/// Not sealed: a host derives from it to carry what only its own resolvers read, such as a credential.
/// </remarks>
public record DiscoveryRequest
{
    /// <summary>The codebase to scan: a local path or a git repository.</summary>
    public required string Source { get; init; }

    /// <summary>Which resolver claims <see cref="Source"/>; <see langword="null"/> detects it from the string.</summary>
    /// <remarks>
    /// Only resolvers read it, so a host can add a kind this project does not know. Naming any kind, even an
    /// unknown one, skips the local path fallback.
    /// </remarks>
    public string? SourceKind { get; init; }

    /// <summary>
    /// Limits discovery to integrations matching an ecosystem and/or name glob. Null (or
    /// <see cref="DiscoveryFilter.None"/>) discovers everything.
    /// </summary>
    public DiscoveryFilter? Filter { get; init; }
}
