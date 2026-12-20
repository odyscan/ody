using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Starts a scan: loads the integration, runs the pre-scan steps, and plans what to ask the detectors.</summary>
public sealed class ScanPlanner(
    IScanStore store,
    IEnumerable<IPreScanStep> preScanSteps,
    IEnumerable<IVersionMetadataComparer> metadataComparers,
    ILogger<ScanPlanner> logger)
{
    private static readonly TimeSpan NotesRetryWindow = TimeSpan.FromDays(7);
    private const int NotesRetryLimit = 20;

    private const EnrichmentKind NotesUpgradableBelow = EnrichmentKind.ChangelogSection;

    private readonly List<IPreScanStep> _preScanSteps = [.. preScanSteps];
    private readonly IReadOnlyDictionary<string, IVersionMetadataComparer> _metadataComparers = metadataComparers.ByEcosystem();

    /// <summary>The integration to scan, or <c>null</c> when it is not found or has no sources.</summary>
    internal async Task<ScanTarget?> LoadAsync(Guid integrationId, CancellationToken ct)
    {
        var target = await LoadScanTargetAsync(integrationId, ct);
        if (target is null)
        {
            logger.LogWarning("Integration {IntegrationId} not found", integrationId);
            return null;
        }

        if (target.Sources.Count == 0)
        {
            logger.LogWarning("Integration {IntegrationId} has no sources; skipping the scan", integrationId);
            return null;
        }

        return target;
    }

    private async Task<ScanTarget?> LoadScanTargetAsync(Guid integrationId, CancellationToken ct)
    {
        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.load");
        var target = await store.LoadScanTargetAsync(integrationId, ct);
        activity?.SetTag("found", target is not null);
        return target;
    }

    /// <summary>
    /// Runs the pre-scan steps, then saves in one call the source URLs they rewrote and the sources they added.
    /// </summary>
    internal async Task RunPreScanStepsAsync(ScanTarget target, IScanProgressReporter progressReporter, CancellationToken ct)
    {
        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.probe");

        var originalUrls = target.Sources.ToDictionary(s => s.Id, s => s.Url);
        foreach (var step in _preScanSteps)
            await step.RunAsync(target, progressReporter, ct);

        var rewritten = target.Sources
            .Where(s => originalUrls.TryGetValue(s.Id, out var url) && url != s.Url)
            .ToList();
        var added = target.Sources.Where(s => !originalUrls.ContainsKey(s.Id)).ToList();
        if (rewritten.Count > 0 || added.Count > 0)
            await store.PersistProbedSourcesAsync(rewritten, added, ct);
    }

    /// <summary>
    /// Charges each source whose credential the store could not resolve, and returns the descriptors of the
    /// sources left to scan.
    /// </summary>
    internal List<ConfiguredSource> PrepareSources(ScanTarget target)
    {
        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.scan.build_sources");

        ScanSources.ChargeCredentialFailures(target.Sources, logger);
        var descriptors = ScanSources.Descriptors(target);

        activity?.SetTag("source.count", descriptors.Count);
        return descriptors;
    }

    internal async Task<ScanPlan> PlanAsync(
        ScanTarget target, List<ConfiguredSource> sourceDescriptors, CancellationToken ct)
    {
        var awaitingNotes = await store.ClaimVersionsAwaitingNotesAsync(
            target.Id, DateTime.UtcNow - NotesRetryWindow, NotesUpgradableBelow, target.TracksPrerelease,
            NotesRetryLimit, ct);
        var runVersions = target.RunVersionsWithFloor;
        var awaitingMetadata = await VersionsAwaitingMetadataAsync(target, runVersions, ct);
        var heldVersions = await store.GetVersionStringsAsync(target.Id, ct);

        var request = new ScanRequest(
            target.Id,
            target.Name,
            target.Ecosystem,
            target.LatestKnownVersion,
            sourceDescriptors,
            IncludePrerelease: true)
        {
            VersionsAwaitingNotes = awaitingNotes.ToDictionary(a => a.Key, a => a.Value.ReleasedAt),
            VersionsAwaitingMetadata = awaitingMetadata,
            HeldVersions = heldVersions,
            TracksPrerelease = target.TracksPrerelease,
        };

        return new ScanPlan(request, awaitingNotes, runVersions);
    }

    /// <summary>
    /// The run versions whose stored metadata the ecosystem's comparer cannot read, so the scan asks the
    /// detectors for it. A bag a failed fetch left thin stays awaited until a fetch succeeds.
    /// </summary>
    private async Task<IReadOnlyList<string>> VersionsAwaitingMetadataAsync(
        ScanTarget target, IReadOnlyList<string> runVersions, CancellationToken ct)
    {
        if (runVersions.Count == 0 || !_metadataComparers.TryGetValue(target.Ecosystem, out var comparer))
            return [];

        List<string> awaiting = [];
        await foreach (var (batch, stored) in store.StoredInBatchesAsync(target.Id, runVersions, ct))
        {
            awaiting.AddRange(batch.Where(v =>
                !stored.TryGetValue(v, out var row) || !comparer.CanCompare(row.Metadata)));
        }

        return awaiting;
    }
}
