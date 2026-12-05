using System.Text.Json.Nodes;

namespace Odyssey.Reporting.Models;

/// <summary>
/// One version in a report, with its changelog texts. <paramref name="VersionString"/> is the version as written,
/// such as "1.2.3" or "v2.0.0". <paramref name="ReleaseDate"/> is <see cref="DateTime.MinValue"/> when unknown.
/// <paramref name="Metadata"/> is the version's registry metadata, or null when there is none. Kept apart from
/// the scan side's <c>VersionDelta</c>, since the two change for different reasons.
/// </summary>
public sealed record VersionChangelog(
    string VersionString,
    DateTime ReleaseDate,
    IReadOnlyList<string> Notes,
    JsonObject? Metadata
)
{
    /// <summary>Where the version's kept notes can be read in full; empty when unknown.</summary>
    public string NotesUrl { get; init; } = string.Empty;
}
