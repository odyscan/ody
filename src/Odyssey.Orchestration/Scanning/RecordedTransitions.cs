namespace Odyssey.Orchestration.Scanning;

/// <summary>What <see cref="TransitionRecorder"/> recorded for a scan's deltas.</summary>
/// <param name="NewTransitionCount">How many transitions it created; existing ones are not counted.</param>
/// <param name="VersionToTransitionId">Each delta's transition, new or already recorded, by version string.</param>
internal sealed record RecordedTransitions(
    int NewTransitionCount,
    IReadOnlyDictionary<string, Guid> VersionToTransitionId);
