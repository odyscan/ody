using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One appearance of an integration in one manifest. <c>ResolvedVersion</c> is the offline version (exact or floor),
/// null when only a scan or lock file can tell; <c>Constraint</c> is the raw range, null for a bare version.
/// <c>Metadata</c> is keyed by ecosystem and compared by reference, so duplicate removal ignores it.
/// </summary>
public sealed record IntegrationOccurrence(
    string ManifestPath,
    string? Constraint,
    string? ResolvedVersion,
    bool IsFrozen,
    JsonObject? Metadata = null);
