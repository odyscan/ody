using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// The rows a scan's deltas add, in delta order: a version for each delta not stored yet, and the <c>Steps</c>
/// recording takes besides storing rows. <c>VersionToTransitionId</c> holds each delta's transition, new or
/// recorded. Worked out from what is stored, with no I/O; only new ids and a missing date come from the clock.
/// </summary>
internal sealed record TransitionPlan(
    IReadOnlyList<IntegrationVersion> NewVersions,
    IReadOnlyList<TransitionStep> Steps,
    IReadOnlyDictionary<string, Guid> VersionToTransitionId)
{
    public IReadOnlyList<VersionTransition> NewTransitions { get; } =
        [.. Steps.Select(s => s.NewTransition).OfType<VersionTransition>()];

    /// <summary>
    /// Plans <paramref name="deltas"/> in order. Each chains from the version before it, starting at the
    /// floor, unless its directive names the stored version it starts from.
    /// </summary>
    public static TransitionPlan For(
        Guid latestKnownVersionId,
        IReadOnlyList<VersionDelta> deltas,
        IReadOnlyDictionary<string, IntegrationVersion> storedVersions,
        IReadOnlyDictionary<(Guid FromVersionId, Guid ToVersionId), Guid> storedTransitions)
    {
        var versions = new Dictionary<string, IntegrationVersion>(storedVersions);
        var recorded = storedTransitions.Keys.ToHashSet();
        var newVersions = new List<IntegrationVersion>();
        var steps = new List<TransitionStep>();
        var versionToTransitionId = new Dictionary<string, Guid>();
        var lastVersionId = latestKnownVersionId;

        foreach (var delta in deltas)
        {
            if (!versions.TryGetValue(delta.VersionString, out var version))
            {
                version = IntegrationVersion.For(delta);
                newVersions.Add(version);
                versions[delta.VersionString] = version;
            }

            var directedFrom = DirectedFrom(delta, versions);
            var key = (FromVersionId: directedFrom?.Id ?? lastVersionId, ToVersionId: version.Id);
            if (directedFrom is null)
                lastVersionId = version.Id;
            else if (directedFrom.Id == version.Id)
                continue;

            if (recorded.Add(key))
            {
                var transition = delta.TransitionBetween(key.FromVersionId, key.ToVersionId);
                steps.Add(new TransitionStep(delta, transition, RepeatedFrom: null));
                versionToTransitionId[delta.VersionString] = transition.Id;
            }
            else if (storedTransitions.TryGetValue(key, out var storedTransitionId))
            {
                if (directedFrom is not null)
                    steps.Add(new TransitionStep(delta, NewTransition: null, directedFrom));

                versionToTransitionId[delta.VersionString] = storedTransitionId;
            }
        }

        return new TransitionPlan(newVersions, steps, versionToTransitionId);
    }

    /// <summary>Each delta's version, plus the stored version a directed delta starts from.</summary>
    public static List<string> VersionsToLoad(IReadOnlyList<VersionDelta> deltas) =>
    [
        .. deltas
            .SelectMany(d => new[] { d.VersionString, d.TransitionDirective?.FromVersion ?? string.Empty })
            .Where(v => v.Length > 0)
            .Distinct(),
    ];

    /// <summary>
    /// The stored version a delta's directive says its transition starts from, or <c>null</c> to chain
    /// from the previous delta.
    /// </summary>
    private static IntegrationVersion? DirectedFrom(
        VersionDelta delta, IReadOnlyDictionary<string, IntegrationVersion> versions) =>
        delta.TransitionDirective?.FromVersion is { Length: > 0 } from
        && versions.TryGetValue(from, out var stored)
            ? stored
            : null;
}
