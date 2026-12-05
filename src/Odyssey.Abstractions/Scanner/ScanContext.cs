using Odyssey.Abstractions.Versioning;

namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Scan details for one detector call. Log <c>IntegrationName</c>, never the source URL, which may carry credentials.
/// <c>AfterVersion</c> is a budget hint, not a filter: a detector may also return older versions its fetch holds,
/// flagged <see cref="VersionInfo.IsRestatementCandidate"/>. <c>IncludePrerelease</c> false means stable releases
/// only. <c>DetectorState</c> is what this source's detector returned on its last committed scan, or empty; opaque.
/// </summary>
public sealed record ScanContext(
    string IntegrationName,
    string? AfterVersion,
    bool IncludePrerelease = false,
    string DetectorState = ""
)
{
    /// <summary>
    /// Older versions a project runs whose metadata the store lacks. A change report compares the baseline's
    /// metadata, so a detector with thin candidates returns these whole, at one request each.
    /// </summary>
    public IReadOnlyList<string> VersionsAwaitingMetadata { get; init; } = [];

    /// <summary>
    /// Every version the store holds. A backport among the candidates is recorded like a new version
    /// (<see cref="KnownVersionSetExtensions.BackportsAmong"/>), so a detector with thin candidates returns
    /// those whole.
    /// </summary>
    public IReadOnlyList<string> HeldVersions { get; init; } = [];
}
