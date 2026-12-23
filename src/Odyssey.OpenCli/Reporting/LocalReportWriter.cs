using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Versioning;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// Writes one <c>change_reports</c> row per scan that finds something: an update from the baseline to the newest
/// stable version the registry still offers, or a current-version report (an advisory, a standing no longer
/// <c>offered</c>, a deprecation). Retires the rows the new one supersedes. A scan that
/// reaches an open update's versions again changes it only as <see cref="ReportRefresh"/> allows.
/// </summary>
internal sealed class LocalReportWriter(
    ILocalStore localStore,
    ChangeReportStore reports,
    UpdateReportWriter updates,
    ReportInputsReader reader,
    ILogger<LocalReportWriter> logger) : IReportWriter
{
    /// <inheritdoc />
    public async Task<ReportWriteResult> WriteReportsAsync(ReportWriteContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        using var activity = OpenCliTelemetry.Source.StartActivity("report.write", ActivityKind.Internal);
        activity?.SetTag("integration.id", context.IntegrationId.ToString());

        var open = await OpenUpdateAsync(context, ct).ConfigureAwait(false);
        var newDeltas = UpdateDeltas(
            context, context.VersionDeltas.Where(d => context.VersionToTransitionId.ContainsKey(d.VersionString)));
        var movesTo = newDeltas.Count == 0
            ? await ReconcileOpenUpdateAsync(context, open, ct).ConfigureAwait(false)
            : newDeltas;
        if (movesTo.Count > 0 && !IsSameUpgrade(open, movesTo))
        {
            return await updates.WriteAsync(context, movesTo, activity, ct).ConfigureAwait(false);
        }

        var refreshed = await RefreshOpenUpdateAsync(context, open, newDeltas, ct).ConfigureAwait(false);
        return refreshed + await new CurrentVersionReportWriter(reader, reports, logger)
            .WriteAsync(context, activity, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Updates the open update report that stays, when this scan can say more than the one that wrote it: on an online
    /// rescan, or when <paramref name="newDeltas"/> has new versions below its target or prereleases above it.
    /// </summary>
    private async Task<ReportWriteResult> RefreshOpenUpdateAsync(
        ReportWriteContext context, ChangeReportRecord? open, List<VersionDelta> newDeltas, CancellationToken ct)
    {
        var rescanned = context.CheckAdvisories ? UpdateDeltas(context, context.RecordedDeltas) : [];
        var deltas = newDeltas.Count > 0 ? newDeltas : rescanned;
        return IsSameUpgrade(open, deltas)
            ? await updates.RefreshAsync(context, open, deltas, ct).ConfigureAwait(false)
            : ReportWriteResult.None;
    }

    private static bool IsSameUpgrade([NotNullWhen(true)] ChangeReportRecord? open, List<VersionDelta> deltas) =>
        open is not null
        && deltas.Count > 0
        && string.Equals(open.ToVersion, deltas[^1].VersionString, StringComparison.Ordinal);

    private async Task<ChangeReportRecord?> OpenUpdateAsync(ReportWriteContext context, CancellationToken ct) =>
        (await reports.ListAsync(context.IntegrationId, ct).ConfigureAwait(false))
            .FirstOrDefault(r => r.IsUpdateFrom(UpdateReportPlan.BaselineOf(context.LatestKnownVersion)));

    /// <summary>
    /// On a rescan, moves the open update report when the registry's standing changed under it: its target was
    /// withdrawn, or a newer version is offered again. Retires it when no target is left.
    /// </summary>
    /// <returns>The versions the update moves to, or empty when it stays or was retired.</returns>
    private async Task<List<VersionDelta>> ReconcileOpenUpdateAsync(
        ReportWriteContext context, ChangeReportRecord? open, CancellationToken ct)
    {
        var deltas = UpdateDeltas(context, context.RecordedDeltas);
        var target = deltas.Count > 0 ? deltas[^1].VersionString : null;
        var targetOffered = target is not null
            && RegistryStandingGrade.FindingMayRetire(context.ConcludedStanding(target));

        if (open is null)
        {
            return targetOffered && !await IsWhollyFrozenAsync(context, ct).ConfigureAwait(false) ? deltas : [];
        }

        var openTargetWithdrawn = RegistryStandingGrade.IsFinding(context.ConcludedStanding(open.ToVersion));
        var newerTargetOffered = targetOffered && target is not null && VersionNormalizer.IsNewerThan(target, open.ToVersion);
        if (!openTargetWithdrawn && !newerTargetOffered)
        {
            return [];
        }

        if (target is null)
        {
            await reports.UpsertAsync([], [open], ct).ConfigureAwait(false);
            logger.LogRetired([open], "withdrawn target");
        }

        return deltas;
    }

    /// <summary>
    /// Whether every occurrence is frozen. Only then can an override notice retire the update, and writing the
    /// update back on a rescan would make the two replace each other on every scan.
    /// </summary>
    private async Task<bool> IsWhollyFrozenAsync(ReportWriteContext context, CancellationToken ct) =>
        (await localStore.ListOccurrencesAsync(context.IntegrationId, ct).ConfigureAwait(false))
            .Select(o => o.IsFrozen)
            .ToFrozenState() == FrozenState.Frozen;

    /// <summary>
    /// The versions an update report covers, oldest first: up to the newest stable one the registry still offers.
    /// Prereleases are left out unless the workspace runs one. Empty when no version is both.
    /// </summary>
    /// <param name="context">The scan's report context.</param>
    /// <param name="versions">The scan's versions above the floor, each with a recorded transition.</param>
    private static List<VersionDelta> UpdateDeltas(ReportWriteContext context, IEnumerable<VersionDelta> versions)
    {
        var tracksPrerelease = VersionNormalizer.IsPrerelease(context.LatestKnownVersion);
        var byVersion = VersionNormalizer.SortBy(
            versions.Where(d => VersionNormalizer.IsReported(d.VersionString, tracksPrerelease)),
            d => d.VersionString);

        var aboveTarget = byVersion.Reverse().TakeWhile(d => !IsUpdateTarget(context, d.VersionString)).Count();
        return [.. byVersion.SkipLast(aboveTarget)];
    }

    private static bool IsUpdateTarget(ReportWriteContext context, string version) =>
        !VersionNormalizer.IsPrerelease(version)
        && !RegistryStandingGrade.IsFinding(context.ConcludedStanding(version));
}
