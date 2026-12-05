using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>
/// One integration in the review drill-down. The interactive view edits only <see cref="IsTracked"/>.
/// <c>ResolvedVersion</c> is null when unknown; <c>Manifests</c> is empty for a removed integration.
/// <c>Occurrences</c> and <c>Metadata</c> feed the JSON view. A null <c>Scope</c> means no scope column.
/// </summary>
public sealed record ReviewRow(
    string Ecosystem,
    string Identifier,
    string? ResolvedVersion,
    bool IsTracked,
    FrozenState FrozenState,
    IReadOnlyList<string> Manifests,
    ReviewState State,
    IReadOnlyList<IntegrationOccurrence>? Occurrences = null,
    JsonObject? Metadata = null,
    string? Scope = null);
