using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.Reporting.Models;

/// <summary>
/// What a change report is built from: one integration's upgrade between two versions.
/// <paramref name="Ecosystem"/> is the ecosystem key, such as <c>"nuget"</c>, <c>"npm"</c> or <c>"rest-api"</c>.
/// <paramref name="VersionChangelogs"/> holds the versions being reported on, oldest first, each with its notes:
/// the last one is the target.
/// </summary>
public sealed record ReportRequest(
    string IntegrationName,
    string Ecosystem,
    string FromVersion,
    string ToVersion,
    IReadOnlyList<VersionChangelog> VersionChangelogs
)
{
    /// <summary>
    /// The registry metadata of <see cref="FromVersion"/>, or null when there is none. The target's is the
    /// last changelog's <see cref="VersionChangelog.Metadata"/>.
    /// </summary>
    public JsonObject? BaselineMetadata { get; init; }

    /// <summary>What the target removed from the public API, when the host compared the two packages.</summary>
    public PublicApiComparison PublicApi { get; init; } = PublicApiComparison.None;

    /// <summary>
    /// Whether a migration guide names a major this upgrade crosses, or may do because nobody could look. It keeps
    /// a major bump High when the notes show no breaking change.
    /// </summary>
    public bool MayHaveMajorMigrationGuide { get; init; }

    /// <summary>
    /// Whether prerelease notes that may list a breaking change could not be read. It keeps a major bump High when
    /// no breaking change is found.
    /// </summary>
    public bool HasUnreadPrereleaseNotes { get; init; }
}
