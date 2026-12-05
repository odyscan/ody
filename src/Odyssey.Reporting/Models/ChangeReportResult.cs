namespace Odyssey.Reporting.Models;

/// <summary>A generated change report.</summary>
public sealed record ChangeReportResult(
    string Summary,
    Severity Severity,
    ChangeReportMetadata Metadata
);
