using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Receives a scan's progress events, for example to show them live or log them.</summary>
public interface IScanProgressReporter
{
    Task ReportStartedAsync(Guid integrationId, string integrationName, CancellationToken ct = default);
    Task ReportProbingAsync(Guid integrationId, string sourceUrl, CancellationToken ct = default);
    Task ReportScanningAsync(Guid integrationId, int sourceCount, CancellationToken ct = default);
    Task ReportVersionsFoundAsync(Guid integrationId, int versionCount, CancellationToken ct = default);

    /// <summary>
    /// Reports that the scan finished. <paramref name="versionsFound"/> counts for the whole scan.
    /// <paramref name="reportsCreated"/> counts reports for this reporter's audience: the pipeline passes
    /// its total, and a decorating reporter may pass on a narrower count.
    /// </summary>
    Task ReportCompletedAsync(Guid integrationId, int versionsFound, int reportsCreated, CancellationToken ct = default);

    Task ReportFailedAsync(Guid integrationId, string error, CancellationToken ct = default);

    /// <summary>
    /// Reports the enrichment sources the scan stopped asking, so a summary can say why versions have no
    /// notes. A no-op by default.
    /// </summary>
    Task ReportParkedAsync(Guid integrationId, IReadOnlyList<ParkedSource> parked, CancellationToken ct = default) =>
        Task.CompletedTask;

    /// <summary>
    /// Reports how many new versions got no notes, by <see cref="Models.VersionDelta.NoNotesReason"/>, so a
    /// summary can count them. Raised only when there are some. A no-op by default.
    /// </summary>
    Task ReportVersionsWithoutNotesAsync(
        Guid integrationId, IReadOnlyDictionary<string, int> countsByReason, CancellationToken ct = default) =>
        Task.CompletedTask;

    /// <summary>
    /// Reports how many stored versions this scan gave better notes: <paramref name="recovered"/> had none,
    /// <paramref name="upgraded"/> had weak ones. Raised only when either is above zero. A no-op by default.
    /// </summary>
    Task ReportNotesImprovedAsync(Guid integrationId, int recovered, int upgraded, CancellationToken ct = default) =>
        Task.CompletedTask;
}
