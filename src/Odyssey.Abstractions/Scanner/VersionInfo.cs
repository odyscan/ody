namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// A version found by a version detector. <c>ReleasedAt</c> is UTC; <c>Metadata</c> is keyed by ecosystem.
/// <c>IsRestatementCandidate</c> marks a known version carried out of the same fetch to restate its registry facts,
/// rather than a new version to enrich and report; the detector decides, since it owns the rule.
/// </summary>
public sealed record VersionInfo(
    string Version,
    DateTime? ReleasedAt,
    string? Metadata = null,
    bool IsRestatementCandidate = false
)
{
    /// <summary>The package's homepage as the registry states it for this version; empty when it names none.</summary>
    public string Homepage { get; init; } = string.Empty;
}
