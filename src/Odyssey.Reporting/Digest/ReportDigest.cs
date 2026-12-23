using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Scanner;
using Odyssey.Reporting.Changelogs;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Digest;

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

    /// <summary>The reason given for versions whose scan recorded none.</summary>
    public const string NoReasonRecorded = "no reason recorded";

    private static readonly IReadOnlyDictionary<string, string> NoVersions = new Dictionary<string, string>();

    /// <summary>The versions that brought a breaking change, newest first, the ones left out for room included.</summary>
    public IReadOnlyList<string> BreakingVersions { get; init; } = [];

    /// <summary>The maintainers' guides for the majors the report crosses, lowest first.</summary>
    public IReadOnlyList<MigrationGuide> MigrationGuides { get; init; } = [];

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

        var (statedBy, deprecatedBy) = BroughtBy(versions);
        var breakingBy = metadata.BreakingChangeVersions is { Count: > 0 } recorded ? recorded : statedBy;
        var ranked = new Ranking(versions, toVersion);
        var room = Math.Max(0, MaxEntries - advisories.Count);
        var allBreaking = ranked.Entries(metadata.BreakingChanges, breakingBy);
        var (breaking, moreBreaking) = Fit(allBreaking, ref room);
        var (deprecations, moreDeprecations) = Fit(ranked.Entries(metadata.Deprecations, deprecatedBy), ref room);
        var (compatibility, moreCompatibility) = Fit(ranked.Entries(metadata.CompatibilityNotes, NoVersions), ref room);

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
            GapsByReason(withoutNotes))
        {
            BreakingVersions = [.. allBreaking.Select(e => e.Version).Distinct(StringComparer.Ordinal)],
        };
    }

    /// <summary>
    /// The oldest version whose notes state each breaking change, and each deprecation, apart: one text can be
    /// deprecated in one release and removed in a later one.
    /// </summary>
    private static (Dictionary<string, string> Breaking, Dictionary<string, string> Deprecated) BroughtBy(
        IReadOnlyList<DigestVersion> versions)
    {
        var breaking = new Dictionary<string, string>(StringComparer.Ordinal);
        var deprecated = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var version in versions)
        {
            var classification = ChangelogClassifier.ClassifyVersion(version.Notes);
            foreach (var text in classification.BreakingChanges)
            {
                breaking.TryAdd(text, version.Version);
            }

            foreach (var text in classification.Deprecations)
            {
                deprecated.TryAdd(text, version.Version);
            }
        }

        return (breaking, deprecated);
    }

    private static NotesGapCount[] GapsByReason(IEnumerable<DigestVersion> withoutNotes) =>
    [
        .. withoutNotes
            .GroupBy(v => v.NoNotesReason.Length > 0 ? v.NoNotesReason : NoReasonRecorded, StringComparer.Ordinal)
            .Select(g => new NotesGapCount(g.Key, g.Count()))
            .OrderByDescending(g => g.Versions),
    ];

    private static (DigestEntry[] Shown, int More) Fit(DigestEntry[] entries, ref int room)
    {
        var shown = entries.Take(room).ToArray();
        room -= shown.Length;
        return (shown, entries.Length - shown.Length);
    }

    /// <summary>Puts each change on its version, the target when none states it, newest first.</summary>
    private sealed class Ranking(IReadOnlyList<DigestVersion> versions, string toVersion)
    {
        private readonly Dictionary<string, int> _position = versions.Select((v, index) => (v.Version, index))
            .DistinctBy(v => v.Version, StringComparer.Ordinal)
            .ToDictionary(v => v.Version, v => v.index, StringComparer.Ordinal);

        public DigestEntry[] Entries(IEnumerable<string> texts, IReadOnlyDictionary<string, string> broughtBy) =>
        [
            .. texts
                .Select(text => new DigestEntry(broughtBy.GetValueOrDefault(text, toVersion), text))
                .OrderByDescending(entry => _position.GetValueOrDefault(entry.Version, int.MaxValue)),
        ];
    }
}
