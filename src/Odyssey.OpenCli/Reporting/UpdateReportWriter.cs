using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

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
    PrereleaseNotesLookup prereleaseNotes,
    ICompareLinkFinder compareLinks,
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

        var plan = await PlanAsync(inputs, context, newDeltas, ct).ConfigureAwait(false);
        activity?.SetTag("freeze.disposition", plan.Update.Disposition.ToString());

        var (row, verdict, baselineRow) = await BuildRowsAsync(plan, context, ct).ConfigureAwait(false);

        var created = await UpsertAsync(inputs, row, baselineRow, ct).ConfigureAwait(false);

        var baselineResult = baselineRow is null ? ReportWriteResult.None : CountBaseline(plan, verdict, baselineRow);
        if (created)
        {
            LogWritten(plan, activity);
        }

        return plan.Update.Result(created) + baselineResult;
    }

    /// <summary>
    /// Updates <paramref name="open"/> in place when this scan, which found <paramref name="deltas"/>, can say more than
    /// the scan that wrote it. Its advisories and freeze stay: the current-version write that follows grades them.
    /// </summary>
    public async Task<ReportWriteResult> RefreshAsync(
        ReportWriteContext context, ChangeReportRecord open, IReadOnlyList<VersionDelta> deltas, CancellationToken ct)
    {
        if (!ReportRefresh.MayImprove(open.Content, UpdateReportPlan.Listed(deltas))
            || await FreshContentAsync(context, open, deltas, ct).ConfigureAwait(false) is not { } fresh)
        {
            return ReportWriteResult.None;
        }

        var refresh = new ReportRefresh(open.Content, fresh);
        if (!refresh.Improves)
        {
            return ReportWriteResult.None;
        }

        await reports
            .UpsertAsync(open with { GeneratedAt = DateTime.UtcNow, Content = refresh.Fresh }, [], ct)
            .ConfigureAwait(false);
        LogUpdated(open, refresh.SaysSomethingNew);
        return refresh.SaysSomethingNew && !open.IsSuppressed ? ReportWriteResult.UpdatedOnly : ReportWriteResult.None;
    }

    /// <summary>What this scan would say in <paramref name="open"/>, or null when the integration is gone.</summary>
    private async Task<ChangeReportContent?> FreshContentAsync(
        ReportWriteContext context, ChangeReportRecord open, IReadOnlyList<VersionDelta> deltas, CancellationToken ct)
    {
        var inputs = await reader
            .ReadAsync(context.IntegrationId, context.LatestKnownVersion, context.CheckAdvisories, ct)
            .ConfigureAwait(false);
        if (inputs is null)
        {
            return null;
        }

        var plan = await PlanAsync(inputs, context, deltas, ct).ConfigureAwait(false);
        var body = await GenerateAsync(plan, context, ct).ConfigureAwait(false);
        return plan.Content(body.Generated, open.Content.SecurityAdvisories, body.HasUnreadNotes);
    }

    private async Task<UpdateReportPlan> PlanAsync(
        ReportInputs inputs, ReportWriteContext context, IReadOnlyList<VersionDelta> deltas, CancellationToken ct)
    {
        var plan = UpdateReportPlan.For(inputs, context.LatestKnownVersion, deltas);
        var guides = await migrationGuides
            .ForAsync(inputs.Entry, plan.FromVersion, plan.Deltas, online: context.CheckAdvisories, ct)
            .ConfigureAwait(false);
        var compareLink = !plan.HasBaseline ? CompareLink.None
            : !context.CheckAdvisories ? CompareLink.NotLookedUp
            : await compareLinks.FindAsync(context.Sources, plan.FromVersion, plan.ToVersion, ct).ConfigureAwait(false);
        return plan with { MigrationGuides = guides, CompareLink = compareLink };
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

    /// <summary>The update row, and the baseline's verdict and row when it has a finding of its own.</summary>
    private async Task<(ChangeReportRecord Row, CurrentVersionVerdict Verdict, ChangeReportRecord? BaselineRow)> BuildRowsAsync(
        UpdateReportPlan plan, ReportWriteContext context, CancellationToken ct)
    {
        var body = await GenerateAsync(plan, context, ct).ConfigureAwait(false);

        var verdict = plan.GradeBaseline(context.ConcludedStanding(plan.FromVersion), body.BaselineDeprecation);
        return (plan.Row(body.Generated, body.HasUnreadNotes), verdict, plan.BaselineRow(verdict));
    }

    /// <summary>The report body, whether notes or guides went unread, and the baseline's deprecation note or empty.</summary>
    private sealed record ReportBody(ChangeReportResult Generated, bool HasUnreadNotes, string BaselineDeprecation);

    private async Task<ReportBody> GenerateAsync(
        UpdateReportPlan plan, ReportWriteContext context, CancellationToken ct)
    {
        var (baselineMetadata, baselineDeprecation) = await reader
            .ReadVersionAsync(plan.Inputs.Entry, plan.FromVersion, canBeStored: plan.HasBaseline, ct)
            .ConfigureAwait(false);
        var request = await prereleaseNotes
            .AddToAsync(plan.Request(baselineMetadata), context, ct)
            .ConfigureAwait(false);
        var generated = await reportGenerator.GenerateAsync(request, ct).ConfigureAwait(false);

        var hasUnreadNotes = !context.CheckAdvisories
            || request.HasUnreadPrereleaseNotes
            || plan.MigrationGuides.CouldNotLook
            || plan.Deltas.Any(d => d.HasUnansweredSource);
        return new ReportBody(generated, hasUnreadNotes, baselineDeprecation);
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

    private void LogUpdated(ChangeReportRecord open, bool saysSomethingNew) =>
        logger.Log(
            saysSomethingNew ? LogLevel.Information : LogLevel.Debug,
            "Updated change report for {Ecosystem}/{Name} {From}→{To} ({Change}).",
            open.Ecosystem,
            open.Identifier,
            open.FromVersion,
            open.ToVersion,
            saysSomethingNew ? "newly read notes or guides" : "nothing new to read");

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
