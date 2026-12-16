using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>What one <c>ody scan</c> run found, as the text and JSON writers show it.</summary>
internal sealed record ScanOutcome(
    string RepositoryPath,
    IReadOnlyList<ScanIntegrationResult> Results,
    IReadOnlyList<CredentialDenialReport> CredentialDenials,
    int PrunedReports,
    TransitiveScanSummary Transitive)
{
    /// <summary>Enrichment sources the scan parked, summed by source type.</summary>
    public IReadOnlyList<ParkedSourceSummary> ParkedSources { get; init; } = [];

    public IReadOnlyList<NotesGap> NotesGaps => NotesGap.From(Results);

    /// <summary>
    /// The open reports after the scan, so the summary can tell what needs action; null when they could not be
    /// read, and the summary then lists every integration.
    /// </summary>
    public IReadOnlyList<ChangeReportRecord>? OpenReports { get; init; }

    /// <summary>The results by ecosystem, then identifier, in ordinal order.</summary>
    public IEnumerable<ScanIntegrationResult> OrderedResults =>
        Results
            .OrderBy(r => r.Entry.Ecosystem, StringComparer.Ordinal)
            .ThenBy(r => r.Entry.Identifier, StringComparer.Ordinal);
}
