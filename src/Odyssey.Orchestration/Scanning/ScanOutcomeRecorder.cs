using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Records how a scan went: each source's health, and how the scan ended (completed, no usable source, a
/// lost write race, or a failure).
/// </summary>
public sealed class ScanOutcomeRecorder(IScanStore store, ILogger<ScanOutcomeRecorder> logger)
{
    /// <summary>Charges each source with what its own detector or enricher reported.</summary>
    internal void ChargeSources(IEnumerable<ScanSourceState> sources, IReadOnlyDictionary<Guid, Exception?> outcomes) =>
        ScanSources.ChargeOutcomes(sources, outcomes, logger);

    internal async Task NoUsableSourcesAsync(ScanRun run, CancellationToken ct)
    {
        logger.LogWarning("Integration {IntegrationId} has no usable sources", run.IntegrationId);
        await store.PersistSourceStatesAsync(run.Target.Sources, ct);
        await run.Progress.ReportFailedAsync(run.IntegrationId, "No usable sources", ct);
    }

    internal async Task CompleteAsync(ScanRun run, ScanResult scanResult, int reportsWritten, CancellationToken ct)
    {
        foreach (var source in run.Target.Sources)
        {
            if (scanResult.DetectorStates.TryGetValue(source.Id, out var state))
                source.KeepDetectorState(state);
        }

        await store.PersistSourceStatesAsync(run.Target.Sources, ct);
        OdysseyMetrics.CompletedScans.Add(1, new KeyValuePair<string, object?>("result", "success"));
        await run.Progress.ReportCompletedAsync(run.IntegrationId, scanResult.Versions.Count, reportsWritten, ct);
    }

    /// <summary>
    /// Reports a lost race with a concurrent scan without persisting, since persisting is what failed. It says
    /// nothing about the sources: counting it would let routine contention mark a popular source unreachable.
    /// </summary>
    internal async Task OnStorageConflictAsync(ScanRun run, ScanStorageConflictException ex, Activity? activity)
    {
        logger.LogWarning(
            ex,
            "Another write to integration {IntegrationId} finished first; " +
            "leaving source health as it is.",
            run.IntegrationId);
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        OdysseyMetrics.CompletedScans.Add(1, new KeyValuePair<string, object?>("result", "conflict"));

        await ReportFailureAsync(run, ex);
    }

    internal async Task OnScanFailedAsync(
        ScanRun run, Exception ex, Activity? activity, CancellationToken cancellationToken)
    {
        logger.LogError(ex, "Failed to scan integration {IntegrationId}", run.IntegrationId);
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        OdysseyMetrics.CompletedScans.Add(1, new KeyValuePair<string, object?>("result", "failure"));

        await PersistSourceStatesAfterFailureAsync(run);

        var callerCancelled = ex is OperationCanceledException && cancellationToken.IsCancellationRequested;
        if (!callerCancelled)
            await ReportFailureAsync(run, ex);
    }

    /// <summary>Saves the sources even after a cancel, and never throws, so it can't hide the failure that led here.</summary>
    private async Task PersistSourceStatesAfterFailureAsync(ScanRun run)
    {
        try
        {
            await store.PersistSourceStatesAsync(run.Target.Sources, CancellationToken.None);
        }
        catch (Exception saveEx)
        {
            logger.LogError(saveEx, "Failed to save the failure state for integration {IntegrationId}", run.IntegrationId);
        }
    }

    /// <summary>Reports the failure even after a cancel, and never throws: it must not hide the failure it reports.</summary>
    private async Task ReportFailureAsync(ScanRun run, Exception failure)
    {
        try
        {
            await run.Progress.ReportFailedAsync(
                run.IntegrationId, ScanSources.DescribeFailure(failure), CancellationToken.None);
        }
        catch (Exception reportEx)
        {
            logger.LogError(reportEx, "Failed to report scan failure for integration {IntegrationId}", run.IntegrationId);
        }
    }
}
