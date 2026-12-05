using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One integration found in one file. <c>Version</c> resolves offline (exact, floor or lock version), null when only
/// a scan or lock file can tell, as for an npm caret. <c>SourceUrl</c> is the registry URL to poll; <c>Constraint</c>
/// the raw range (<c>^19.0.0</c>), null for a bare version or lock entry. <c>IsFrozen</c>: the constraint fixes one
/// version (NuGet <c>[1.2.3]</c>), outranking a lock file. <c>Metadata</c> is keyed by ecosystem; paths are relative.
/// </summary>
public sealed record DiscoveredIntegration(
    string Identifier,
    string? Version,
    string Ecosystem,
    string SourceUrl,
    string SourceFilePath,
    string? Constraint = null,
    bool IsFrozen = false,
    JsonObject? Metadata = null
);
