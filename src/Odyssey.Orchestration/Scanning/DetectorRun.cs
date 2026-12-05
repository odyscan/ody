using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What one scan's detectors returned.</summary>
/// <param name="Detection">Every detector's versions together, enumerated only when every detector enumerated.</param>
/// <param name="Outcomes">Each source's outcome by source id: null when its detector answered, else the failure.</param>
/// <param name="DetectorStates">The state each source's detector returned, for the sources that returned one.</param>
internal sealed record DetectorRun(
    VersionDetection Detection,
    IReadOnlyDictionary<Guid, Exception?> Outcomes,
    IReadOnlyDictionary<Guid, string> DetectorStates);
