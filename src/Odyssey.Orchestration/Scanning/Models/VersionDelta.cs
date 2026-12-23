using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// A version the scan found, with the release notes each source gave it. <paramref name="ReleaseDate"/> is
/// <see cref="DateTime.MinValue"/> when unknown.
/// </summary>
public sealed record VersionDelta(
    string VersionString,
    DateTime ReleaseDate,
    IReadOnlyList<VersionEnrichment> Enrichments,
    JsonObject? Metadata
)
{
    private static readonly JsonSerializerOptions MetadataSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// An instruction an <see cref="IScanDeltaProcessor"/> attached for the pipeline to apply when it
    /// records this delta's transition.
    /// </summary>
    public TransitionDirective? TransitionDirective { get; init; }

    /// <summary>
    /// Why this version has no notes, per source, such as
    /// <c>github-releases: rate-limited; changelog: returned nothing</c>, or <c>no source configured</c>.
    /// Empty when any source gave notes, or when a scan did not build the delta.
    /// </summary>
    public string NoNotesReason { get; init; } = string.Empty;

    /// <summary>
    /// Whether a source could not be asked about this version, such as when it was rate-limited, or a changelog its
    /// notes link to or its package ships could not be read, so notes may be missing. False when a scan did not build the delta.
    /// </summary>
    public bool HasUnansweredSource { get; init; }

    /// <summary>
    /// A new transition to this delta, breaking when its directive forces it, with the directive's metadata
    /// or else the delta's.
    /// </summary>
    internal VersionTransition TransitionBetween(Guid fromVersionId, Guid toVersionId) => new()
    {
        Id = Guid.CreateVersion7(),
        FromVersionId = fromVersionId,
        ToVersionId = toVersionId,
        HasBreakingChanges = TransitionDirective?.ForceBreaking == true,
        Metadata = (TransitionDirective?.TransitionMetadata ?? Metadata)?.ToJsonString(MetadataSerializerOptions),
    };
}
