using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What a scan found for one version.</summary>
/// <param name="Version">The version asked about.</param>
/// <param name="Sources">What each source answered.</param>
/// <param name="Notes">The notes the version ends up with.</param>
/// <param name="MayHaveMissedNotes">Whether a changelog that is no source, linked or shipped, went unread.</param>
internal sealed record VersionAnswer(
    string Version, IReadOnlyList<SourceAnswer> Sources, List<VersionEnrichment> Notes, bool MayHaveMissedNotes)
{
    public bool HasUnansweredSource => MayHaveMissedNotes || Sources.Any(source => source.WentUnanswered);

    /// <summary>Whether a source answered without all it could have read, so the answer is not saved.</summary>
    public bool HasReadGap { get; init; }

    /// <summary>The page the version's notes could not be read from; empty when none.</summary>
    public string UnreadNotesPage { get; init; } = string.Empty;

    /// <summary>Why the version has no notes, per source; empty when it has some.</summary>
    public string NoNotesReason
    {
        get => field ?? (Notes.Count > 0 ? string.Empty : SourceAnswer.NoNotesReason(Sources));
        private init;
    }

    /// <summary>What an earlier scan found, with no source asked.</summary>
    public static VersionAnswer From(SavedAnswer saved) =>
        new(saved.Version, [], [.. saved.Notes], MayHaveMissedNotes: false)
        {
            NoNotesReason = saved.NoNotesReason,
            UnreadNotesPage = saved.UnreadNotesPage,
        };
}
