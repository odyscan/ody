using System.Text.Json.Nodes;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// An instruction an <see cref="IScanDeltaProcessor"/> attaches to a <see cref="VersionDelta"/>, which the
/// pipeline applies, without reading it, only when it creates a new transition for that delta; the stored
/// version is left as it is. <c>TransitionMetadata</c> replaces the delta's own on the new transition, unless null.
/// </summary>
public sealed record TransitionDirective(bool ForceBreaking, JsonObject? TransitionMetadata)
{
    /// <summary>
    /// The stored version the transition starts from, in place of the previous delta in the chain, or
    /// <see cref="string.Empty"/> to chain as usual. Unlike the rest of the directive it applies to an
    /// existing transition too, since it decides which transition that is. A delta that names it does
    /// not move the chain on, and one that names its own version gets no transition.
    /// </summary>
    public string FromVersion { get; init; } = string.Empty;

    /// <summary>A directive that starts the transition at <paramref name="version"/> and changes nothing else.</summary>
    internal static TransitionDirective From(string version) =>
        new(ForceBreaking: false, TransitionMetadata: null) { FromVersion = version };
}
