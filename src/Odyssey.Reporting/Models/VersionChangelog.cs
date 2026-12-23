using System.Text.Json.Nodes;
using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Models;

/// <summary>
/// One version in a report, with its notes from each source, best first. <paramref name="VersionString"/> is as
/// written ("1.2.3", "v2.0.0"); <paramref name="ReleaseDate"/> is <see cref="DateTime.MinValue"/> when unknown;
/// <paramref name="Metadata"/> is null without registry metadata. Kept apart from the scan side's
/// <c>VersionDelta</c>, since the two change for different reasons.
/// </summary>
public sealed record VersionChangelog(
    string VersionString,
    DateTime ReleaseDate,
    IReadOnlyList<string> Notes,
    JsonObject? Metadata
)
{
    /// <summary>
    /// How many of the last <see cref="Notes"/> are weak: registry text that can cover every version, so it adds no
    /// breaking changes to better notes.
    /// </summary>
    public int WeakNotes { get; init; }

    /// <summary>
    /// The version's prereleases with their notes, oldest first. They are read only for breaking changes, and only when
    /// <see cref="Notes"/> list none.
    /// </summary>
    public IReadOnlyList<PrereleaseNotes> Prereleases { get; init; } = [];

    /// <summary>Where the version's kept notes can be read in full; empty when unknown.</summary>
    public string NotesUrl { get; init; } = string.Empty;

    /// <summary>The items its notes list, with the breaking changes of its prereleases when they list none.</summary>
    internal ChangelogClassification Classify()
    {
        var own = ChangelogClassifier.ClassifyVersion(Notes, WeakNotes);
        return own.BreakingChanges.Length > 0 ? own : own with { BreakingChanges = PrereleaseBreakingChanges() };
    }

    /// <summary>Each breaking change once, with the oldest prerelease that lists it.</summary>
    private string[] PrereleaseBreakingChanges() =>
    [
        .. Prereleases
            .SelectMany(
                p => ChangelogClassifier.ClassifyVersion(p.Notes).BreakingChanges,
                (p, text) => (Text: text, p.VersionString))
            .DistinctBy(b => b.Text, StringComparer.Ordinal)
            .Select(b => $"{b.Text} (from {b.VersionString})"),
    ];
}
