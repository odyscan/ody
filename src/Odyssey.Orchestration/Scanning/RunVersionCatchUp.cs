using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Records the versions a project runs that no row holds, and tells the hooks of each run version the scan
/// recorded.
/// </summary>
public sealed class RunVersionCatchUp(
    IScanStore store,
    IEnumerable<IRunVersionsRecordedHook> runVersionsRecordedHooks,
    ILogger<RunVersionCatchUp> logger)
{
    private readonly List<IRunVersionsRecordedHook> _runVersionsRecordedHooks = [.. runVersionsRecordedHooks];

    /// <summary>
    /// Records, with no transition, each candidate we do not hold that a project runs, or no advisory pass
    /// could ever check it, then tells the hooks. A lost race is left: the other scan's row is as good.
    /// <paramref name="unheld"/> are the candidates no row holds in any spelling the ecosystem counts as the same.
    /// </summary>
    internal async Task CatchUpAsync(
        ScanTarget target, IReadOnlyList<string> runVersions, IReadOnlyList<VersionInfo> unheld, CancellationToken ct)
    {
        if (runVersions.Count == 0 || unheld.Count == 0)
            return;

        var missing = UnheldRunVersions(unheld, runVersions);
        if (missing.Count == 0)
            return;

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.run_versions.catch_up");
        activity?.SetTag("integration.id", target.Id.ToString());
        activity?.SetTag("catch_up.missing.count", missing.Count);

        if (await RecordUnlessRaceLostAsync(activity, target.Id, missing, ct))
            await TellRecordedAsync(target.Id, [.. missing.Select(v => v.Version)], ct);
    }

    /// <summary>Records <paramref name="missing"/>; false when another scan recorded them first.</summary>
    private async Task<bool> RecordUnlessRaceLostAsync(
        Activity? activity, Guid integrationId, List<IntegrationVersion> missing, CancellationToken ct)
    {
        try
        {
            await store.PersistVersionsAndTransitionsAsync(integrationId, missing, [], ct);
            activity?.SetTag("catch_up.outcome", "recorded");
            logger.LogInformation(
                "Recorded {Count} version(s) of integration {IntegrationId} that a tracked project uses: {Versions}",
                missing.Count, integrationId, string.Join(", ", missing.Select(v => v.Version)));
            return true;
        }
        catch (ScanStorageConflictException ex)
        {
            activity?.SetTag("catch_up.outcome", "lost_race");
            logger.LogWarning(
                ex,
                "Another scan was recording versions {Versions} of integration {IntegrationId} at the same time; " +
                "the next scan records any still missing.",
                string.Join(", ", missing.Select(v => v.Version)), integrationId);
            return false;
        }
    }

    /// <summary>
    /// A backport is recorded with the deltas, not by <see cref="CatchUpAsync"/>, so the hooks hear of one a
    /// project runs here.
    /// </summary>
    internal Task TellBackportsRecordedAsync(
        Guid integrationId, IReadOnlyList<string> runVersions, IReadOnlyList<VersionDelta> backports, CancellationToken ct) =>
        TellRecordedAsync(
            integrationId,
            [.. backports.Select(b => b.VersionString).Where(v => runVersions.Contains(v, StringComparer.OrdinalIgnoreCase))],
            ct);

    /// <summary>
    /// A new row for each unheld candidate a project runs. Matched ignoring case; of two spellings, the one
    /// the project runs is kept.
    /// </summary>
    private static List<IntegrationVersion> UnheldRunVersions(
        IReadOnlyList<VersionInfo> unheld, IReadOnlyList<string> runVersions)
    {
        var run = runVersions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var runExactly = runVersions.ToHashSet(StringComparer.Ordinal);
        return
        [
            .. unheld
                .Where(c => run.Contains(c.Version))
                .OrderByDescending(c => runExactly.Contains(c.Version))
                .DistinctBy(c => c.Version, StringComparer.OrdinalIgnoreCase)
                .Select(IntegrationVersion.Unheld),
        ];
    }

    private async Task TellRecordedAsync(Guid integrationId, IReadOnlyList<string> recorded, CancellationToken ct)
    {
        if (recorded.Count == 0)
            return;

        foreach (var hook in _runVersionsRecordedHooks)
            await hook.OnRecordedAsync(integrationId, recorded, ct);
    }
}
