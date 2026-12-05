using System.Text.Json.Nodes;

namespace Odyssey.OpenCli.Store;

/// <summary>One manifest that declares an integration: its constraint and the version it resolves to.</summary>
internal sealed record OccurrenceRecord
{
    public required Guid IntegrationId { get; init; }

    /// <summary>Repository-relative path to the manifest.</summary>
    public required string ManifestPath { get; init; }

    /// <summary>
    /// The raw constraint when it has range syntax (e.g. "^19.0.0", "[1.0,2.0)"); null for a bare version or none.
    /// </summary>
    public string? Constraint { get; init; }

    /// <summary>The version this resolves to offline; null when only a scan or lock file can tell.</summary>
    public string? ResolvedVersion { get; init; }

    /// <summary>
    /// True when the constraint pins one version under the ecosystem's rules; false for a floor or open range.
    /// </summary>
    public required bool IsFrozen { get; init; }

    /// <summary>
    /// Ecosystem-namespaced context (e.g. <c>{ "nuget": { "tfm": [..] } }</c>); null when the discoverer gave none.
    /// </summary>
    public JsonObject? Metadata { get; init; }
}
