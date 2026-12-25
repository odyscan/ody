using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>What a scan found for one version.</summary>
/// <param name="Version">The version asked about.</param>
/// <param name="Sources">What each source answered.</param>
/// <param name="Notes">The notes the version ends up with.</param>
/// <param name="MayHaveMissedNotes">Whether a changelog that is no source, linked or shipped, went unread.</param>
internal sealed record VersionAnswer(
    string Version, IReadOnlyList<SourceAnswer> Sources, List<VersionEnrichment> Notes, bool MayHaveMissedNotes)
{
    public bool HasUnansweredSource => MayHaveMissedNotes || Sources.Any(source => source.WentUnanswered);
}
