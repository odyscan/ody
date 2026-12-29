using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Reporting;

/// <summary>The report write of a scan that created no transition: grades the version the workspace runs.</summary>
/// <remarks>
/// An advisory an open update report states gets no row here. Only the consolidated version is graded: a report on any
/// other version would be deleted by <c>ReportPruner</c> on the same scan, which also retires this row once the
/// workspace moves off it.
/// </remarks>
internal sealed class CurrentVersionReportWriter(
    ReportInputsReader reader, ChangeReportStore reports, ILogger<LocalReportWriter> logger)
{
    /// <summary>Grades the version in use, and writes or retires its report beside the open update report.</summary>
    /// <param name="context">The scan's report context.</param>
    /// <param name="refreshed">What this scan already counted on the open update report.</param>
    /// <param name="withdrawn">The open update report the caller retires after this write, or null.</param>
    /// <param name="activity">The report write's span.</param>
    /// <param name="ct">Cancels the write.</param>
    public async Task<ReportWriteResult> WriteAsync(
        ReportWriteContext context, ReportWriteResult refreshed, ChangeReportRecord? withdrawn, Activity? activity, CancellationToken ct)
    {
        var version = context.LatestKnownVersion;
        var stored = await reader.ReadAsync(context.IntegrationId, version, context.Online, ct).ConfigureAwait(false);
        if (stored is null)
        {
            return refreshed;
        }

        var read = withdrawn is null ? stored : stored.Without(withdrawn);
        var facts = await FactsAsync(read, context, version, ct).ConfigureAwait(false);
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(facts);

        var (inputs, freezeRegraded) = await RegradeUpdateRowsAsync(read, version, verdict, ct).ConfigureAwait(false);
        activity?.SetTag("report.freeze_regraded", freezeRegraded);

        if (!inputs.UpdateStatesAdvisories(version))
        {
            return refreshed + await WriteOrRetireAsync(inputs, context, version, verdict, ct).ConfigureAwait(false);
        }

        var isNewlyUpdated = refreshed.Updated == 0 && inputs.UpdateStatesMoreThan(read, version);
        return refreshed
            + (isNewlyUpdated ? ReportWriteResult.UpdatedOnly : ReportWriteResult.None)
            + verdict.Result(reportCreated: false, suppressionStands: true)
            + await WriteOrRetireAsync(inputs, context, version, BesideTheAdvisories(facts), ct).ConfigureAwait(false);
    }

    private async Task<CurrentVersionFacts> FactsAsync(
        ReportInputs inputs, ReportWriteContext context, string version, CancellationToken ct)
    {
        var (_, deprecation) = await reader
            .ReadVersionAsync(inputs.Entry, version, canBeStored: !string.IsNullOrWhiteSpace(version), ct)
            .ConfigureAwait(false);
        return inputs.FactsOn(version, context.ConcludedStanding(version), deprecation);
    }

    /// <summary>
    /// The verdict on what the update report's advisories leave to say. They already lifted the freeze, so it neither
    /// hides the notice nor counts as lifted twice.
    /// </summary>
    private static CurrentVersionVerdict BesideTheAdvisories(CurrentVersionFacts facts) =>
        FreezeSuppressionPolicy.GradeCurrentVersion(facts with
        {
            FrozenState = FrozenState.None,
            HasAdvisory = false,
            AdvisoryUnavailable = false,
            HasStatedAdvisory = false,
        });

    private Task<ReportWriteResult> WriteOrRetireAsync(
        ReportInputs inputs, ReportWriteContext context, string version, CurrentVersionVerdict verdict, CancellationToken ct) =>
        verdict.WritesRow
            ? WriteNoticeAsync(inputs, version, verdict, ct)
            : RetireStaleRowsAsync(inputs, context, version, verdict, ct);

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
            var restamped = CurrentVersionRowChanges.Restamped(suppressedRows.Except(withdrawn));
            await reports.UpsertAsync(restamped, withdrawn, ct).ConfigureAwait(false);
            logger.LogRetired(
                withdrawn, inputs.UpdateStatesAdvisories(version) ? "covered by the update report" : "withdrawn advisory");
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
