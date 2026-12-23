using System.Collections.ObjectModel;
using Odyssey.Abstractions;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// What an <see cref="IReportWriter"/> writes reports from. Reports are written against
/// <paramref name="LatestKnownVersion"/>, the scan floor. <paramref name="VersionToTransitionId"/> maps each version
/// string to its transition.
/// </summary>
public sealed record ReportWriteContext(
    Guid IntegrationId,
    string LatestKnownVersion,
    IReadOnlyList<VersionDelta> VersionDeltas,
    IReadOnlyDictionary<string, Guid> VersionToTransitionId
)
{
    /// <summary>
    /// <c>false</c> for an offline run (<c>--no-enrichment</c>): the writer then marks a frozen integration
    /// as not checked instead of looking up advisories online.
    /// </summary>
    public bool CheckAdvisories { get; init; } = true;

    /// <summary>
    /// Where the registry stands on each version this scan concluded on, by version string. Every conclusion,
    /// not only changes: <see cref="RegistryStanding.Offered"/> retires a standing report as
    /// <see cref="RegistryStanding.Removed"/> raises one. A version left out is left as it was.
    /// </summary>
    /// <remarks>Passed in rather than read back from the version's row, because storing it may fail.</remarks>
    public IReadOnlyDictionary<string, RegistryStanding> Standing { get; init; } =
        ReadOnlyDictionary<string, RegistryStanding>.Empty;

    /// <summary>
    /// The standing this scan concluded on <paramref name="version"/>, or null: an incomplete list, a private feed
    /// or a failed source.
    /// </summary>
    public RegistryStanding? ConcludedStanding(string version) =>
        Standing.TryGetValue(version, out var concluded) ? concluded : null;

    /// <summary>
    /// On a scan that created no transition, the versions above the floor it saw again, each already recorded.
    /// The update report they once made may need to move when a version's <see cref="Standing"/> changed.
    /// Only the Open CLI's writer reads it.
    /// </summary>
    public IReadOnlyList<VersionDelta> RecordedDeltas { get; init; } = [];

    /// <summary>
    /// The scan's sources, for a writer that looks up more notes. Empty on a scan that found no new version.
    /// </summary>
    public IReadOnlyList<ConfiguredSource> Sources { get; init; } = [];

    /// <summary>
    /// Whether the scan created a transition. Without one, the writer grades only the version each project
    /// runs. Only both lists empty means none, so a delta is never dropped.
    /// </summary>
    public bool HasTransitions => VersionDeltas.Count > 0 || VersionToTransitionId.Count > 0;

    /// <summary>
    /// The context of a scan that created no transition: it found no new version, or every transition it
    /// found already existed. <paramref name="latestKnownVersion"/> is the scan floor to grade;
    /// <see cref="string.Empty"/> means none was resolved, and the writer treats the version as not checkable.
    /// </summary>
    public static ReportWriteContext WithoutTransitions(Guid integrationId, string latestKnownVersion) =>
        new(integrationId, latestKnownVersion, [], ReadOnlyDictionary<string, Guid>.Empty);
}
