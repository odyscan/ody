namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// An integration to scan, as an <see cref="IScanStore"/> loaded it. <paramref name="Ecosystem"/> is the
/// integration's ecosystem key, lower-cased, such as "nuget" or "npm". <paramref name="LatestKnownVersion"/> is the
/// floor to scan after, from what the store knows (the local store uses the workspace's version); <c>null</c> means
/// no floor, so every version is reported. A pre-scan step may add to <paramref name="Sources"/>.
/// </summary>
public sealed record ScanTarget(
    Guid Id,
    string Name,
    string Ecosystem,
    string? PackageId,
    string? LatestKnownVersion,
    List<ScanSourceState> Sources
)
{
    /// <summary>
    /// The versions projects run. A restatement candidate the store does not hold is recorded when it is
    /// one of these, or no advisory check could ever reach it. <see cref="RunVersionsWithFloor"/> adds the floor.
    /// </summary>
    public IReadOnlyList<string> RunVersions { get; init; } = [];

    /// <summary>
    /// Whether any project reports on this integration's prereleases. A hosted project sets it; a workspace
    /// tracks them when the version it runs is a prerelease.
    /// </summary>
    public bool TracksPrerelease { get; init; }

    /// <summary>The version reports are written against: the floor, or empty when there is none.</summary>
    internal string ReportFloor => LatestKnownVersion ?? string.Empty;

    /// <summary>
    /// The versions projects run, plus the floor. A local store's floor is the version its workspace runs,
    /// and the baseline of every report that store writes.
    /// </summary>
    internal IReadOnlyList<string> RunVersionsWithFloor =>
        string.IsNullOrWhiteSpace(LatestKnownVersion)
            ? RunVersions
            : [.. RunVersions.Append(LatestKnownVersion).Distinct(StringComparer.OrdinalIgnoreCase)];
}
