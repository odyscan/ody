using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What the scan asks the detectors, plus the stored state it needs again once they answer.</summary>
internal sealed record ScanPlan(
    ScanRequest Request,
    IReadOnlyDictionary<string, NotesAwaitingRetry> AwaitingNotes,
    IReadOnlyList<string> RunVersions);
