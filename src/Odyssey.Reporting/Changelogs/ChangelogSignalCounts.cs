namespace Odyssey.Reporting.Changelogs;

/// <summary>How many lines each of the classifier's patterns classified, of the non-heading lines scanned.</summary>
/// <remarks>
/// A failed match is silent, so <c>LinesClassified</c> against <c>LinesScanned</c> is the only way to
/// notice that a changelog style stopped matching.
/// </remarks>
internal readonly record struct ChangelogSignalCounts(
    int LinesScanned,
    int LinesClassified,
    int Section,
    int BreakingMarker,
    int Imperative,
    int Verb,
    int Conventional,
    int Label,
    int BareVerb)
{
    public static ChangelogSignalCounts operator +(ChangelogSignalCounts left, ChangelogSignalCounts right) => new(
        left.LinesScanned + right.LinesScanned,
        left.LinesClassified + right.LinesClassified,
        left.Section + right.Section,
        left.BreakingMarker + right.BreakingMarker,
        left.Imperative + right.Imperative,
        left.Verb + right.Verb,
        left.Conventional + right.Conventional,
        left.Label + right.Label,
        left.BareVerb + right.BareVerb);
}
