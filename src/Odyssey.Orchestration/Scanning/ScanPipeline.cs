using System.Diagnostics;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Runs a scan end to end against an <see cref="IScanStore"/>. Pre-scan steps, delta processors,
/// transition enrichers, run-version hooks and the report writer plug in.
/// </summary>
public sealed class ScanPipeline(
    IIntegrationScanner scanner,
    IReportWriter reportWriter,
    ScanPlanner planner,
    TransitionRecorder transitionRecorder,
    ScanConcluder concluder,
    RunVersionCatchUp runVersionCatchUp,
    ScanOutcomeRecorder outcomes)
{
    /// <summary>
    /// Scans one integration: finds new versions, records them, and writes its reports. A null
    /// <paramref name="progressReporter"/> reports nothing. <paramref name="checkAdvisories"/> is <c>false</c> for an
    /// offline run (<c>--no-enrichment</c>): the report writer then marks a frozen integration as not checked.
    /// </summary>
    public async Task<ReportWriteResult> ExecuteScanAsync(
        Guid integrationId,
        IScanProgressReporter? progressReporter = null,
        bool checkAdvisories = true,
        CancellationToken cancellationToken = default)
    {
        progressReporter ??= NullScanProgressReporter.Instance;

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan");
        activity?.SetTag("integration.id", integrationId.ToString());

        var target = await planner.LoadAsync(integrationId, cancellationToken);
        if (target is null)
            return ReportWriteResult.None;

        await progressReporter.ReportStartedAsync(integrationId, target.Name, cancellationToken);

        var run = new ScanRun(integrationId, target, progressReporter, checkAdvisories);
        return await ScanCountedAsync(run, activity, cancellationToken);
    }

    /// <summary>
    /// <see cref="ScanAsync"/> counted as an active scan and timed, with its failures recorded before they rethrow.
    /// </summary>
    private async Task<ReportWriteResult> ScanCountedAsync(ScanRun run, Activity? activity, CancellationToken ct)
    {
        OdysseyMetrics.ActiveScans.Add(1);
        var sw = Stopwatch.StartNew();

        try
        {
            return await ScanAsync(run, activity, ct);
        }
        catch (ScanStorageConflictException ex)
        {
            await outcomes.OnStorageConflictAsync(run, ex, activity);
            throw;
        }
        catch (Exception ex)
        {
            await outcomes.OnScanFailedAsync(run, ex, activity, ct);
            throw;
        }
        finally
        {
            OdysseyMetrics.ActiveScans.Add(-1);
            OdysseyMetrics.ScanDuration.Record(sw.Elapsed.TotalMilliseconds);
        }
    }

    private async Task<ReportWriteResult> ScanAsync(ScanRun run, Activity? activity, CancellationToken ct)
    {
        var plan = await PlanAsync(run, activity, ct);
        if (plan is null)
            return ReportWriteResult.None;

        var scanResult = await DetectAsync(run, plan, activity, ct);
        var conclusions = await ConcludeAsync(run, plan, scanResult, ct);

        ReportWriteResult reportResult;
        if (scanResult.FoundNothingNew)
        {
            reportResult = await RestateAndReportAsync(run, plan, conclusions, ct);
        }
        else
        {
            reportResult = await PersistAndReportAsync(run, plan, scanResult, conclusions, ct);
            activity?.SetTag("report.count", reportResult.Written);
        }

        await outcomes.CompleteAsync(run, scanResult, reportResult.Written, ct);

        return reportResult;
    }

    /// <summary>Runs the pre-scan steps and plans the scan; null when no source is usable.</summary>
    private async Task<ScanPlan?> PlanAsync(ScanRun run, Activity? activity, CancellationToken ct)
    {
        await planner.RunPreScanStepsAsync(run.Target, run.Progress, ct);

        var sourceDescriptors = planner.PrepareSources(run.Target);
        if (sourceDescriptors.Count == 0)
        {
            await outcomes.NoUsableSourcesAsync(run, ct);
            return null;
        }

        activity?.SetTag("source.count", sourceDescriptors.Count);

        await run.Progress.ReportScanningAsync(run.IntegrationId, sourceDescriptors.Count, ct);

        return await planner.PlanAsync(run.Target, sourceDescriptors, ct);
    }

    /// <summary>Asks the scanner, then charges each source what its own detector reported.</summary>
    private async Task<ScanResult> DetectAsync(ScanRun run, ScanPlan plan, Activity? activity, CancellationToken ct)
    {
        ScanResult scanResult;
        using (var detectActivity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.detect"))
        {
            scanResult = await scanner.ScanAsync(plan.Request, ct);
            detectActivity?.SetTag("version.count", scanResult.Versions.Count);
        }

        outcomes.ChargeSources(run.Target.Sources, scanResult.SourceOutcomes);

        await run.Progress.ReportParkedAsync(run.IntegrationId, scanResult.Parked, ct);

        if (VersionsWithoutNotes(scanResult) is { Count: > 0 } withoutNotes)
        {
            await run.Progress.ReportVersionsWithoutNotesAsync(run.IntegrationId, withoutNotes, ct);
        }

        activity?.SetTag("version.count", scanResult.Versions.Count);

        await run.Progress.ReportVersionsFoundAsync(run.IntegrationId, scanResult.Versions.Count, ct);
        return scanResult;
    }

    private static Dictionary<string, int> VersionsWithoutNotes(ScanResult scanResult) =>
        scanResult.Versions.Concat(scanResult.Backports)
            .Where(v => v.NoNotesReason.Length > 0)
            .CountBy(v => v.NoNotesReason)
            .ToDictionary(StringComparer.Ordinal);

    /// <summary>Concludes on the versions the store holds, and records the run versions no row holds.</summary>
    private async Task<ScanConclusions> ConcludeAsync(
        ScanRun run, ScanPlan plan, ScanResult scanResult, CancellationToken ct)
    {
        var conclusions = await concluder.ConcludeAsync(run.Target, plan, scanResult, ct);
        if (conclusions.NotesRecovered + conclusions.NotesUpgraded > 0)
        {
            await run.Progress.ReportNotesImprovedAsync(
                run.IntegrationId, conclusions.NotesRecovered, conclusions.NotesUpgraded, ct);
        }

        await runVersionCatchUp.CatchUpAsync(run.Target, plan.RunVersions, conclusions.Unheld, ct);
        return conclusions;
    }

    /// <summary>
    /// A scan that found no new version still restates, and still writes reports: a tracked integration whose
    /// current version is vulnerable, or no longer offered, must still surface. This is a hosted scan's usual
    /// path, since its floor moves up. A local floor is the workspace's version, so a local rescan that still lists
    /// versions above it takes <see cref="PersistAndReportAsync"/> and passes them as recorded deltas.
    /// </summary>
    private async Task<ReportWriteResult> RestateAndReportAsync(
        ScanRun run, ScanPlan plan, ScanConclusions conclusions, CancellationToken ct)
    {
        await concluder.RestateAsync(run.Target.Id, conclusions.Restatements, ct);

        return await WriteReportsAsync(ReportContextFor(run, plan, conclusions), ct);
    }

    /// <summary>
    /// Runs the delta processors, records the new versions and transitions, restates held versions, and
    /// writes the reports.
    /// </summary>
    private async Task<ReportWriteResult> PersistAndReportAsync(
        ScanRun run, ScanPlan plan, ScanResult scanResult, ScanConclusions conclusions, CancellationToken ct)
    {
        var target = run.Target;
        var processedDeltas = await transitionRecorder.ProcessDeltasAsync(target.Id, scanResult.Versions, ct);

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.persist");

        var recorded = await transitionRecorder.RecordAsync(target, [.. processedDeltas, .. scanResult.Backports], ct);
        await runVersionCatchUp.TellBackportsRecordedAsync(target.Id, plan.RunVersions, scanResult.Backports, ct);

        await concluder.RestateAsync(target.Id, conclusions.Restatements, ct);

        var recordedNewTransitions = recorded.NewTransitionCount > 0;
        var context = recordedNewTransitions
            ? ReportContextFor(run, plan, conclusions) with
            {
                VersionDeltas = processedDeltas,
                VersionToTransitionId = recorded.VersionToTransitionId,
            }
            : ReportContextFor(run, plan, conclusions) with
            {
                RecordedDeltas = [.. processedDeltas.Where(d => recorded.VersionToTransitionId.ContainsKey(d.VersionString))],
            };
        var reportResult = await WriteReportsAsync(context, ct);

        activity?.SetTag("report.count", reportResult.Written);
        return reportResult;
    }

    /// <summary>
    /// What the scan's one report write reads, with no transitions: a write that grades only the version each
    /// project runs.
    /// </summary>
    private static ReportWriteContext ReportContextFor(ScanRun run, ScanPlan plan, ScanConclusions conclusions) =>
        ReportWriteContext.WithoutTransitions(run.Target.Id, run.Target.ReportFloor) with
        {
            CheckAdvisories = run.CheckAdvisories,
            Standing = conclusions.Standing,
            Sources = plan.Request.Sources,
        };

    /// <summary>The one report write of a scan, whichever path it took.</summary>
    private async Task<ReportWriteResult> WriteReportsAsync(ReportWriteContext context, CancellationToken ct)
    {
        var result = await reportWriter.WriteReportsAsync(context, ct);
        if (result.Written > 0)
            OdysseyMetrics.ReportsGenerated.Add(result.Written);

        return result;
    }
}
