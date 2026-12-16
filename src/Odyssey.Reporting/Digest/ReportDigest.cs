using Odyssey.Abstractions.Advisories;
using Odyssey.Reporting.Changelogs;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Digest;

/// <summary>One version a digest reads, with its notes best first and why it has none.</summary>
public sealed record DigestVersion(string Version, IReadOnlyList<string> Notes, string NoNotesReason);

/// <summary>One change and the version that brought it.</summary>
public sealed record DigestEntry(string Version, string Text);

/// <summary>How many versions have no notes for one reason.</summary>
public sealed record NotesGapCount(string Reason, int Versions);

/// <summary>
/// What matters in a change report, small enough to read in one screen: every advisory, then breaking changes,
/// deprecations and compatibility notes newest version first, while they fit; counts for the rest. Each surface
/// draws it, none builds its own.
/// </summary>
public sealed record ReportDigest(
    IReadOnlyList<SecurityAdvisory> Advisories,
    IReadOnlyList<DigestEntry> BreakingChanges,
    IReadOnlyList<DigestEntry> Deprecations,
    IReadOnlyList<DigestEntry> CompatibilityNotes,
    int MoreBreakingChanges,
    int MoreDeprecations,
    int MoreCompatibilityNotes,
    int NewFeatures,
    int MigrationSteps,
    int Versions,
    int VersionsWithNotes,
    IReadOnlyList<NotesGapCount> NotesGaps)
{
    /// <summary>Advisories and changes shown, so a digest stays near 60 lines. Advisories are never cut.</summary>
    public const int MaxEntries = 30;

    /// <summary>The total of the changes left out for room.</summary>
    public int MoreChanges => MoreBreakingChanges + MoreDeprecations + MoreCompatibilityNotes;

    /// <param name="metadata">The generator's report body.</param>
    /// <param name="versions">The versions the report covers, oldest first.</param>
    /// <param name="advisories">The advisories the report states.</param>
    /// <param name="toVersion">The version a change no version's notes state is put on.</param>
    public static ReportDigest Build(
        ChangeReportMetadata metadata,
        IReadOnlyList<DigestVersion> versions,
        IReadOnlyList<SecurityAdvisory> advisories,
        string toVersion)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(advisories);

        var broughtBy = BroughtBy(versions);
        var position = versions.Select((v, index) => (v.Version, index))
            .DistinctBy(v => v.Version, StringComparer.Ordinal)
            .ToDictionary(v => v.Version, v => v.index, StringComparer.Ordinal);
        DigestEntry[] Entries(IEnumerable<string> texts, Func<string, string> version) =>
        [
            .. texts
                .Select(text => new DigestEntry(version(text), text))
                .OrderByDescending(entry => position.GetValueOrDefault(entry.Version, int.MaxValue)),
        ];

        var room = Math.Max(0, MaxEntries - advisories.Count);
        var (breaking, moreBreaking) = Fit(
            Entries(metadata.BreakingChanges, text => broughtBy.GetValueOrDefault(text, toVersion)), ref room);
        var (deprecations, moreDeprecations) = Fit(
            Entries(metadata.Deprecations, text => broughtBy.GetValueOrDefault(text, toVersion)), ref room);
        var (compatibility, moreCompatibility) = Fit(Entries(metadata.CompatibilityNotes, _ => toVersion), ref room);

        var withoutNotes = versions.Where(v => v.Notes.All(string.IsNullOrWhiteSpace)).ToList();
        return new ReportDigest(
            advisories,
            breaking,
            deprecations,
            compatibility,
            moreBreaking,
            moreDeprecations,
            moreCompatibility,
            metadata.NewFeatures.Length,
            metadata.MigrationSteps.Length,
            versions.Count,
            versions.Count - withoutNotes.Count,
            [
                .. withoutNotes
                    .GroupBy(v => v.NoNotesReason, StringComparer.Ordinal)
                    .Select(g => new NotesGapCount(g.Key, g.Count()))
                    .OrderByDescending(g => g.Versions),
            ]);
    }

    /// <summary>The oldest version whose notes state each breaking change or deprecation.</summary>
    private static Dictionary<string, string> BroughtBy(IReadOnlyList<DigestVersion> versions)
    {
        var broughtBy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var version in versions)
        {
            var classification = ChangelogClassifier.ClassifyVersion(version.Notes);
            foreach (var text in classification.BreakingChanges.Concat(classification.Deprecations))
            {
                broughtBy.TryAdd(text, version.Version);
            }
        }

        return broughtBy;
    }

    private static (DigestEntry[] Shown, int More) Fit(DigestEntry[] entries, ref int room)
    {
        var shown = entries.Take(room).ToArray();
        room -= shown.Length;
        return (shown, entries.Length - shown.Length);
    }
}
