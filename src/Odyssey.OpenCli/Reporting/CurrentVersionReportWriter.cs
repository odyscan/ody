using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Reporting;

/// <summary>The report write of a scan that created no transition: grades the version the workspace runs.</summary>
/// <remarks>
/// Only the consolidated version is graded. A report on any other version would be deleted by
/// <c>ReportPruner</c> on the same scan, and that rule also retires this row once the workspace moves off it.
/// </remarks>
internal sealed class CurrentVersionReportWriter(
    ReportInputsReader reader, ChangeReportStore reports, ILogger<LocalReportWriter> logger)
{
    public async Task<ReportWriteResult> WriteAsync(ReportWriteContext context, Activity? activity, CancellationToken ct)
    {
        var version = context.LatestKnownVersion;

        var read = await reader.ReadAsync(context.IntegrationId, version, context.CheckAdvisories, ct).ConfigureAwait(false);
        if (read is null)
        {
            return ReportWriteResult.None;
        }

        var (_, deprecation) = await reader
            .ReadVersionAsync(read.Entry, version, canBeStored: !string.IsNullOrWhiteSpace(version), ct)
            .ConfigureAwait(false);
        var facts = read.FactsOn(version, context.ConcludedStanding(version), deprecation);
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(facts);

        var (inputs, freezeRegraded) = await RegradeUpdateRowsAsync(read, version, verdict, ct).ConfigureAwait(false);
        activity?.SetTag("report.freeze_regraded", freezeRegraded);

        return verdict.WritesRow
            ? await WriteNoticeAsync(inputs, version, verdict, ct).ConfigureAwait(false)
            : await RetireStaleRowsAsync(inputs, context, version, verdict, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Re-grades the advisories and freeze on each update row from <paramref name="gradedVersion"/>, the version the
    /// workspace runs.
    /// </summary>
    /// <returns>The inputs with the re-graded rows in place, and how many the freeze now hides or reveals.</returns>
    private async Task<(ReportInputs Inputs, int FreezeRegraded)> RegradeUpdateRowsAsync(
        ReportInputs inputs, string gradedVersion, CurrentVersionVerdict verdict, CancellationToken ct)
    {
        var regraded = CurrentVersionRowChanges.Regraded(inputs, gradedVersion, verdict.SurfaceAdvisories);
        if (regraded.Count == 0)
        {
            return (inputs, 0);
        }

        await reports.UpsertAsync(regraded, [], ct).ConfigureAwait(false);
        foreach (var row in regraded)
        {
            logger.LogDebug(
                "Rechecked the advisories and freeze on change report {Ecosystem}/{Name} {From}→{To}: {AdvisoryCount} advisories, suppressed {IsSuppressed}.",
                row.Ecosystem,
                row.Identifier,
                row.FromVersion,
                row.ToVersion,
                row.Content.SecurityAdvisories.Count,
                row.IsSuppressed);
        }

        var freezeRegraded = regraded.Count(
            row => inputs.Existing.Any(old => old.HasSameKey(row) && old.IsSuppressed != row.IsSuppressed));
        return (inputs with { Existing = CurrentVersionRowChanges.Replacing(inputs.Existing, regraded) }, freezeRegraded);
    }

    private async Task<ReportWriteResult> RetireStaleRowsAsync(
        ReportInputs inputs,
        ReportWriteContext context,
        string version,
        CurrentVersionVerdict verdict,
        CancellationToken ct)
    {
        var suppressedRows = verdict.IsSuppressed
            ? inputs.Existing.Where(r => r.IsSuppressed).ToList()
            : [];

        if (verdict.AdvisoryFindingMayRetire)
        {
            var withdrawn = CurrentVersionRowChanges.Withdrawn(inputs.Existing, context, version, verdict);
            await reports.UpsertAsync(CurrentVersionRowChanges.Restamped(suppressedRows), withdrawn, ct).ConfigureAwait(false);
            logger.LogRetired(withdrawn, "withdrawn advisory");
        }
        else
        {
            var lifted = CurrentVersionRowChanges.Lifted(inputs.Existing, context, version, verdict);
            await reports.UpsertAsync([], lifted, ct).ConfigureAwait(false);
            logger.LogRetired(lifted, "lifted standing or deprecation");
        }

        return verdict.Result(reportCreated: false, suppressionStands: suppressedRows.Count > 0);
    }

    private async Task<ReportWriteResult> WriteNoticeAsync(
        ReportInputs inputs, string version, CurrentVersionVerdict verdict, CancellationToken ct)
    {
        var notice = ReportRows.CurrentVersion(
            inputs,
            version,
            ReportRows.Picked(verdict.StatedAdvisories, inputs.Advisories, inputs.StatedCurrentVersionAdvisories(version)),
            verdict);

        var superseded = CurrentVersionRowChanges.SupersededByNotice(inputs.Existing, notice, verdict);
        var created = inputs.IsNew(notice);

        await reports.UpsertAsync(notice, superseded, ct).ConfigureAwait(false);
        logger.LogRetired(superseded, "replaced by a current-version report");

        return verdict.Result(created, suppressionStands: true);
    }
}
