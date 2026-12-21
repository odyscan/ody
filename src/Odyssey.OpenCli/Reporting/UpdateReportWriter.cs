using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Generators;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The report write of a scan that made new versions: one update row to the newest, and a row on the baseline
/// when that version has a finding of its own.
/// </summary>
internal sealed class UpdateReportWriter(
    ReportInputsReader reader,
    ChangeReportStore reports,
    IReportGenerator reportGenerator,
    MigrationGuideLookup migrationGuides,
    ILogger<LocalReportWriter> logger)
{
    public async Task<ReportWriteResult> WriteAsync(
        ReportWriteContext context, IReadOnlyList<VersionDelta> newDeltas, Activity? activity, CancellationToken ct)
    {
        var inputs = await reader
            .ReadAsync(context.IntegrationId, context.LatestKnownVersion, context.CheckAdvisories, ct)
            .ConfigureAwait(false);
        if (inputs is null)
        {
            logger.LogWarning(
                "Cannot write report for unknown integration {IntegrationId}; skipping.",
                context.IntegrationId);
            return ReportWriteResult.None;
        }

        var plan = UpdateReportPlan.For(inputs, context.LatestKnownVersion, newDeltas);
        activity?.SetTag("freeze.disposition", plan.Update.Disposition.ToString());

        var baselineStanding = context.ConcludedStanding(plan.FromVersion);
        var (row, verdict, baselineRow) = await BuildRowsAsync(plan, baselineStanding, ct).ConfigureAwait(false);
        var guides = await migrationGuides
            .ForAsync(inputs.Entry, plan.FromVersion, plan.ToVersion, online: context.CheckAdvisories, ct)
            .ConfigureAwait(false);
        row = row with { Content = row.Content with { MigrationGuides = guides } };

        var created = await UpsertAsync(inputs, row, baselineRow, ct).ConfigureAwait(false);

        var baselineResult = baselineRow is null ? ReportWriteResult.None : CountBaseline(plan, verdict, baselineRow);
        if (created)
        {
            LogWritten(plan, activity);
        }

        return plan.Update.Result(created) + baselineResult;
    }

    /// <summary>Writes the update and baseline rows, and retires every other open row.</summary>
    /// <returns>Whether the update row is new.</returns>
    private async Task<bool> UpsertAsync(
        ReportInputs inputs, ChangeReportRecord row, ChangeReportRecord? baselineRow, CancellationToken ct)
    {
        ChangeReportRecord[] written = baselineRow is null ? [row] : [row, baselineRow];
        var superseded = inputs.Existing.Where(r => !written.Any(r.HasSameKey)).ToList();
        var created = inputs.IsNew(row);

        await reports.UpsertAsync(written, superseded, ct).ConfigureAwait(false);
        logger.LogRetired(superseded, "superseded");
        return created;
    }

    /// <summary>
    /// The update row, and the baseline's verdict and row when it has a finding of its own.
    /// <paramref name="baselineStanding"/> is the standing this scan concluded on the baseline, or null.
    /// </summary>
    private async Task<(ChangeReportRecord Row, CurrentVersionVerdict Verdict, ChangeReportRecord? BaselineRow)> BuildRowsAsync(
        UpdateReportPlan plan, RegistryStanding? baselineStanding, CancellationToken ct)
    {
        var (baselineMetadata, baselineDeprecation) = await reader
            .ReadVersionAsync(plan.Inputs.Entry, plan.FromVersion, canBeStored: plan.HasBaseline, ct)
            .ConfigureAwait(false);
        var generated = await reportGenerator.GenerateAsync(plan.Request(baselineMetadata), ct).ConfigureAwait(false);

        var verdict = plan.GradeBaseline(baselineStanding, baselineDeprecation);
        return (plan.Row(generated), verdict, plan.BaselineRow(verdict));
    }

    private ReportWriteResult CountBaseline(UpdateReportPlan plan, CurrentVersionVerdict verdict, ChangeReportRecord baselineRow)
    {
        var created = plan.Inputs.IsNew(baselineRow);
        if (created)
        {
            logger.LogInformation(
                "Wrote registry-standing report for {Ecosystem}/{Name} {Version} ({Standing}).",
                plan.Inputs.Entry.Ecosystem,
                plan.Inputs.Entry.Identifier,
                plan.FromVersion,
                verdict.Standing?.Word);
        }

        return verdict.Result(created, suppressionStands: true);
    }

    private void LogWritten(UpdateReportPlan plan, Activity? activity)
    {
        logger.LogInformation(
            "Wrote change report for {Ecosystem}/{Name} {From}→{To} ({Count} version(s)).",
            plan.Inputs.Entry.Ecosystem,
            plan.Inputs.Entry.Identifier,
            plan.FromVersion,
            plan.ToVersion,
            plan.Deltas.Count);
        activity?.SetTag("report.versions", plan.Deltas.Count);
    }
}
