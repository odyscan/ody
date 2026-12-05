namespace Odyssey.Orchestration.Scanning;

/// <summary>An <see cref="IScanProgressReporter"/> that does nothing; the default when a scan has no reporter.</summary>
public sealed class NullScanProgressReporter : IScanProgressReporter
{
    public static readonly NullScanProgressReporter Instance = new();

    public Task ReportStartedAsync(Guid integrationId, string integrationName, CancellationToken ct = default) => Task.CompletedTask;
    public Task ReportProbingAsync(Guid integrationId, string sourceUrl, CancellationToken ct = default) => Task.CompletedTask;
    public Task ReportScanningAsync(Guid integrationId, int sourceCount, CancellationToken ct = default) => Task.CompletedTask;
    public Task ReportVersionsFoundAsync(Guid integrationId, int versionCount, CancellationToken ct = default) => Task.CompletedTask;
    public Task ReportCompletedAsync(Guid integrationId, int versionsFound, int reportsCreated, CancellationToken ct = default) => Task.CompletedTask;
    public Task ReportFailedAsync(Guid integrationId, string error, CancellationToken ct = default) => Task.CompletedTask;
}
