using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>
/// An integration already in the store: the baseline <see cref="TrackingReviewBuilder"/> merges a new discovery
/// against. It holds every field a review row needs, so the store is not read again. <c>Identifier</c> is
/// case-sensitive; only a tracked integration is scanned. <c>Occurrences</c> is null when the store keeps only
/// <c>Manifests</c>; <c>Scope</c> is null when the store has none.
/// </summary>
public sealed record PersistedIntegration(
    string Ecosystem,
    string Identifier,
    string? ResolvedVersion,
    bool IsTracked,
    FrozenState FrozenState,
    IReadOnlyList<string> Manifests,
    IReadOnlyList<IntegrationOccurrence>? Occurrences = null,
    JsonObject? Metadata = null,
    string? Scope = null);
