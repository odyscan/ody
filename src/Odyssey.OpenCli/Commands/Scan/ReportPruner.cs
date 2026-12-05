using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Retires change reports whose upgrade was adopted or superseded: the report's <c>from</c> version no
/// longer matches the integration's <see cref="InventoryEntry.ResolvedVersion"/>.
/// </summary>
/// <remarks>Best effort: a failed delete is logged and skipped. The transitive pass retires its own reports.</remarks>
internal sealed class ReportPruner(ChangeReportStore reports, ILogger<ReportPruner> logger)
{
    private static readonly Counter<long> PrunedCounter =
        OpenCliTelemetry.Meter.CreateCounter<long>(
            "odyssey.scan.reports_pruned",
            unit: "{report}",
            description: "Change reports retired because their upgrade was adopted or superseded.");

    /// <summary>
    /// Retires the adopted reports and returns how many it deleted. The reports of <paramref name="failedScans"/>,
    /// the integrations whose scan failed this run, stay: the replacement may not be written yet.
    /// </summary>
    public async Task<int> PruneAdoptedAsync(
        IReadOnlyList<InventoryEntry> inventory,
        IReadOnlyCollection<InventoryEntry> failedScans,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(failedScans);

        var baselines = inventory
            .Where(e => !string.IsNullOrEmpty(e.ResolvedVersion))
            .ToDictionary(e => e.Id, e => e.ResolvedVersion!);
        if (baselines.Count == 0)
        {
            return 0;
        }

        var failedIds = failedScans.Select(e => e.Id).ToHashSet();

        using var activity = OpenCliTelemetry.Source.StartActivity("scan.prune-reports", ActivityKind.Internal);

        var pruned = 0;
        foreach (var report in await reports.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!IsAdopted(report, baselines, failedIds))
            {
                continue;
            }

            try
            {
                await reports.DeleteAsync(report, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SqliteException or IOException)
            {
                logger.LogWarning(
                    ex,
                    "Failed to remove change report {Ecosystem}/{Name} {From}→{To}; leaving it in place.",
                    report.Ecosystem, report.Identifier, report.FromVersion, report.ToVersion);
                continue;
            }

            logger.LogDebug(
                "Retired change report {Ecosystem}/{Name} {From}→{To}; the upgrade is done.",
                report.Ecosystem, report.Identifier, report.FromVersion, report.ToVersion);
            pruned++;
        }

        if (pruned > 0)
        {
            PrunedCounter.Add(pruned);
            activity?.SetTag("scan.reports_pruned", pruned);
            logger.LogInformation("Removed {Count} change report(s) that are done or replaced.", pruned);
        }
        return pruned;
    }

    private static bool IsAdopted(
        ChangeReportRecord report, Dictionary<Guid, string> baselines, HashSet<Guid> failedIds) =>
        report.IntegrationId is { } integrationId
        && baselines.TryGetValue(integrationId, out var baseline)
        && !failedIds.Contains(integrationId)
        && !string.Equals(report.FromVersion, baseline, StringComparison.Ordinal);
}
