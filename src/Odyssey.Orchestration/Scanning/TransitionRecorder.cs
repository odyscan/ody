using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Records a scan's new versions and transitions: runs the delta processors, plans the rows, runs every
/// transition enricher on a new transition, and stores them.
/// </summary>
public sealed class TransitionRecorder(
    IScanStore store,
    IEnumerable<IScanDeltaProcessor> deltaProcessors,
    IEnumerable<ITransitionEnricher> transitionEnrichers,
    ILogger<TransitionRecorder> logger)
{
    private readonly List<IScanDeltaProcessor> _deltaProcessors = [.. deltaProcessors];
    private readonly List<ITransitionEnricher> _transitionEnrichers = [.. transitionEnrichers];

    internal async Task<IReadOnlyList<VersionDelta>> ProcessDeltasAsync(
        Guid integrationId, IReadOnlyList<VersionDelta> deltas, CancellationToken ct)
    {
        if (_deltaProcessors.Count == 0)
            return deltas;

        var context = new ScanDeltaContext(integrationId);
        var processed = deltas;
        foreach (var processor in _deltaProcessors)
            processed = await processor.ProcessAsync(context, processed, ct);

        return processed;
    }

    /// <summary>
    /// Records a version and a transition for each delta, skipping those already stored, chained from the
    /// target's floor.
    /// </summary>
    internal async Task<RecordedTransitions> RecordAsync(
        ScanTarget target, IReadOnlyList<VersionDelta> deltas, CancellationToken ct)
    {
        var latestKnownVersionId = await store.GetOrCreateVersionIdAsync(target.Id, target.LatestKnownVersion, ct);

        using var activity = OrchestrationTelemetry.Source.StartActivity("odyssey.report.transitions.create");
        activity?.SetTag("integration.id", target.Id.ToString());

        var storedVersions = await store.GetExistingVersionsAsync(target.Id, TransitionPlan.VersionsToLoad(deltas), ct);
        var storedTransitions = await LoadExistingTransitionsAsync(target.Id, storedVersions.Values, ct);
        var plan = TransitionPlan.For(latestKnownVersionId, deltas, storedVersions, storedTransitions);

        await EnrichAsync(target.Id, plan, storedVersions.Values, ct);

        var newTransitions = plan.NewTransitions;
        await store.PersistVersionsAndTransitionsAsync(target.Id, plan.NewVersions, newTransitions, ct);

        activity?.SetTag("transition.count", newTransitions.Count);
        return new RecordedTransitions(newTransitions.Count, plan.VersionToTransitionId);
    }

    /// <summary>The stored transitions into the given versions, keyed by their from and to version ids.</summary>
    private async Task<Dictionary<(Guid FromVersionId, Guid ToVersionId), Guid>> LoadExistingTransitionsAsync(
        Guid integrationId, IEnumerable<IntegrationVersion> existingVersions, CancellationToken ct)
    {
        var existingVersionIds = existingVersions.Select(v => v.Id).ToHashSet();
        var transitions = existingVersionIds.Count > 0
            ? await store.GetExistingTransitionsAsync(integrationId, existingVersionIds, ct)
            : [];
        return transitions.ToDictionary(t => (t.FromVersionId, t.ToVersionId), t => t.Id);
    }

    /// <summary>
    /// Runs every enricher on each new transition, and logs each directed delta that went back to a recorded
    /// one, in delta order.
    /// </summary>
    private async Task EnrichAsync(
        Guid integrationId, TransitionPlan plan, IEnumerable<IntegrationVersion> storedVersions, CancellationToken ct)
    {
        var context = new TransitionContext(storedVersions.Concat(plan.NewVersions).ToDictionary(v => v.Id), store);

        foreach (var step in plan.Steps)
        {
            if (step.NewTransition is { } transition)
            {
                foreach (var enricher in _transitionEnrichers)
                    await enricher.EnrichAsync(transition, step.Delta.Metadata, context, ct);
            }
            else
            {
                logger.LogInformation(
                    "Integration {IntegrationId} moved from {FromVersion} to {Version} again; that " +
                    "transition is already recorded, so no new one is written",
                    integrationId, step.RepeatedFrom?.Version, step.Delta.VersionString);
            }
        }
    }

    private sealed class TransitionContext(
        IReadOnlyDictionary<Guid, IntegrationVersion> versionsById,
        IScanStore store) : ITransitionContext
    {
        public async Task<string?> GetFromVersionMetadataAsync(Guid fromVersionId, CancellationToken ct)
        {
            if (versionsById.TryGetValue(fromVersionId, out var version))
                return version.Metadata;

            var fromVersion = await store.GetVersionByIdAsync(fromVersionId, ct);
            return fromVersion?.Metadata;
        }
    }
}
