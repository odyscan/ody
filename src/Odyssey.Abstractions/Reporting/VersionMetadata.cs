using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Reporting;

/// <summary>A version and its metadata bag, which may be missing.</summary>
public sealed record VersionMetadata(string Version, JsonObject? Bag);
