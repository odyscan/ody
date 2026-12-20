using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// A request to scan an integration for new versions and their notes. <paramref name="Ecosystem"/> is its key, such
/// as "nuget". <paramref name="AfterVersion"/> is the baseline, or <c>null</c>; detectors return newer versions as new
/// and older ones as restatement candidates. <see cref="ScanPipeline"/> always includes pre-releases.
/// </summary>
public sealed record ScanRequest(
    Guid IntegrationId,
    string IntegrationName,
    string Ecosystem,
    string? AfterVersion,
    IReadOnlyList<ConfiguredSource> Sources,
    bool IncludePrerelease = false
)
{
    /// <summary>
    /// Stored versions whose notes are empty or weak, with their stored release dates (null when unknown),
    /// to enrich again after the new versions on the same source budget.
    /// </summary>
    internal IReadOnlyDictionary<string, DateTime?> VersionsAwaitingNotes { get; init; } =
        new Dictionary<string, DateTime?>();

    /// <summary>
    /// Whether a project tracks prereleases (<see cref="ScanTarget.TracksPrerelease"/>). When none does, a
    /// prerelease is still recorded, but its notes are not looked up, since no report shows it.
    /// </summary>
    internal bool TracksPrerelease { get; init; }

    /// <summary>
    /// Versions a project runs that the store does not hold in full, for a detector to return with their
    /// whole metadata (<see cref="ScanContext.VersionsAwaitingMetadata"/>).
    /// </summary>
    internal IReadOnlyList<string> VersionsAwaitingMetadata { get; init; } = [];

    /// <summary>
    /// Every version the store holds, so the scan can find backports among the restatement candidates
    /// (<see cref="ScanResult.Backports"/>). Empty finds none.
    /// </summary>
    internal IReadOnlyList<string> HeldVersions { get; init; } = [];

    /// <summary>
    /// The newest version to return, inclusive, or <c>null</c> for no limit. Newer ones are dropped before
    /// they are enriched, so they cost no calls.
    /// </summary>
    public string? UntilVersion { get; init; }

    /// <summary>Whether <paramref name="version"/> is at or below <see cref="UntilVersion"/>, or there is no bound.</summary>
    internal bool IsWithinUntil(string version) =>
        UntilVersion is null || !VersionNormalizer.IsNewerThan(version, UntilVersion);

    /// <summary>The context every detector in this scan shares.</summary>
    internal ScanContext ToScanContext() => new(
        IntegrationName: IntegrationName,
        AfterVersion: AfterVersion,
        IncludePrerelease: IncludePrerelease)
    {
        VersionsAwaitingMetadata = VersionsAwaitingMetadata,
        HeldVersions = HeldVersions,
    };
}
