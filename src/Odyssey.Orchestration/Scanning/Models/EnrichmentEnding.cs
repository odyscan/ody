namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>Why one enrichment source gave a version no notes.</summary>
/// <remarks>
/// The scan sees only a null from the enricher, so the endings only the enricher can tell apart (no source,
/// absent, unreadable) all read <see cref="ReturnedNothing"/> in a report. The enricher's span tag and its own
/// warning tell them apart.
/// </remarks>
public sealed record EnrichmentEnding
{
    /// <summary>The span tag an enricher sets to the <see cref="SpanTag"/> of the ending it saw.</summary>
    internal const string SpanTagName = "enrichment.miss";

    private const string ReturnedNothingText = "returned nothing";

    /// <summary>No candidate source existed.</summary>
    internal static readonly EnrichmentEnding NoSource = SeenByTheEnricher("no-source");

    /// <summary>The source was read and has no entry for this version.</summary>
    internal static readonly EnrichmentEnding Absent = SeenByTheEnricher("absent");

    /// <summary>Content came back but could not be parsed: an enrichment miss, our gap, so it warns.</summary>
    internal static readonly EnrichmentEnding Unreadable = SeenByTheEnricher("unreadable");

    /// <summary>The source could not be read, most often for want of a credential. Warns.</summary>
    public static readonly EnrichmentEnding Unreachable = new("unreachable", "unreachable", countsAgainstParking: true);

    /// <summary>The source was reached and answered with no notes.</summary>
    internal static readonly EnrichmentEnding ReturnedNothing = new(ReturnedNothingText, string.Empty, countsAgainstParking: false);

    /// <summary>The version predates the source's first version, so it was never the source's to answer.</summary>
    internal static readonly EnrichmentEnding BeforeFirstVersion =
        new("before first version", string.Empty, countsAgainstParking: false);

    /// <summary>The package had moved to another repository by this version, so it was never the source's to answer.</summary>
    internal static readonly EnrichmentEnding AfterLastVersion =
        new("after last version", string.Empty, countsAgainstParking: false);

    /// <summary>Parked on a stated wait too long for this scan, or on one stated after the source had its wait.</summary>
    public static readonly EnrichmentEnding RateLimited = new("rate-limited", string.Empty, countsAgainstParking: true);

    /// <summary>Parked after failing on two versions.</summary>
    public static readonly EnrichmentEnding Failing = new("failing", string.Empty, countsAgainstParking: true);

    private EnrichmentEnding(string reportText, string spanTag, bool countsAgainstParking)
    {
        ReportText = reportText;
        SpanTag = spanTag;
        CountsAgainstParking = countsAgainstParking;
    }

    /// <summary>What a report row and the scan summary say for it.</summary>
    public string ReportText { get; }

    /// <summary>The value of <see cref="SpanTagName"/>, or empty when only the scan sees this ending.</summary>
    internal string SpanTag { get; }

    /// <summary>
    /// Whether a version left without notes this way is one the source's parking cost. A source that returned
    /// nothing did answer, and a version before its first or after its last was never its to answer.
    /// </summary>
    internal bool CountsAgainstParking { get; }

    private static EnrichmentEnding SeenByTheEnricher(string spanTag) =>
        new(ReturnedNothingText, spanTag, countsAgainstParking: false);
}
