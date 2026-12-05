using System.Text.Json.Nodes;
using Odyssey.Abstractions;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>What a restatement needs from a held version: its row id, its version as stored, and its bag.</summary>
/// <remarks>
/// Not <see cref="IntegrationVersion"/>: every scan looks up every listed version, and loading their notes too
/// would cost megabytes an hour. <c>Metadata</c> is parsed once by the store, <c>null</c> when absent or not a
/// JSON object. Read it, never edit it: a restatement is decided against it.
/// </remarks>
public sealed record StoredVersionMetadata(
    Guid VersionId,
    string Version,
    JsonObject? Metadata
)
{
    /// <summary>Whether merging <paramref name="incoming"/> into the stored bag would write anything.</summary>
    internal bool WouldChangeWith(JsonObject incoming) => MetadataBag.TryMerge(Metadata, incoming, out _);
}
