using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Keeps what the pipeline reports for one integration (counts, failure, parked sources, notes) for the scan
/// output. One instance per integration; not thread-safe.
/// </summary>
internal sealed class CapturingScanProgressReporter : IScanProgressReporter
{
    public int VersionsFound { get; private set; }
    public int ReportsCreated { get; private set; }
    /// <summary>The reported failure, never blank once one is reported; null while the scan has not failed.</summary>
    public string? FailureMessage { get; private set; }

    public bool HasFailed => FailureMessage is not null;

    public Task ReportStartedAsync(Guid integrationId, string integrationName, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReportProbingAsync(Guid integrationId, string sourceUrl, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReportScanningAsync(Guid integrationId, int sourceCount, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReportVersionsFoundAsync(Guid integrationId, int versionCount, CancellationToken ct = default)
    {
        VersionsFound = versionCount;
        return Task.CompletedTask;
    }

    public Task ReportCompletedAsync(Guid integrationId, int versionsFound, int reportsCreated, CancellationToken ct = default)
    {
        VersionsFound = versionsFound;
        ReportsCreated = reportsCreated;
        return Task.CompletedTask;
    }

    public Task ReportFailedAsync(Guid integrationId, string error, CancellationToken ct = default)
    {
        FailureMessage = string.IsNullOrWhiteSpace(error) ? "Scan failed with no message" : error;
        return Task.CompletedTask;
    }

    public IReadOnlyList<ParkedSource> Parked { get; private set; } = [];

    public Task ReportParkedAsync(Guid integrationId, IReadOnlyList<ParkedSource> parked, CancellationToken ct = default)
    {
        Parked = parked;
        return Task.CompletedTask;
    }

    public IReadOnlyDictionary<string, int> VersionsWithoutNotes { get; private set; } = new Dictionary<string, int>();

    public Task ReportVersionsWithoutNotesAsync(
        Guid integrationId, IReadOnlyDictionary<string, int> countsByReason, CancellationToken ct = default)
    {
        VersionsWithoutNotes = countsByReason;
        return Task.CompletedTask;
    }

    public int NotesRecovered { get; private set; }

    public int NotesUpgraded { get; private set; }

    public Task ReportNotesImprovedAsync(Guid integrationId, int recovered, int upgraded, CancellationToken ct = default)
    {
        NotesRecovered = recovered;
        NotesUpgraded = upgraded;
        return Task.CompletedTask;
    }
}
