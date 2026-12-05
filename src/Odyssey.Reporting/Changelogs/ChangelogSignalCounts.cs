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
    int BareVerb);
