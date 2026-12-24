using NuGet.Versioning;

namespace Odyssey.Abstractions.Versioning;

/// <summary>
/// A release line: all of 2.x, or below 1.0 all of 0.4.x. Moving to a later line may break (semver).
/// </summary>
public static class ReleaseLine
{
    /// <summary>
    /// The first release of the line a version belongs to, cut after its leftmost non-zero part: 2.3.1 is
    /// on 2.0.0, 0.4.2 on 0.4.0, 0.0.3 on 0.0.3.
    /// </summary>
    public static NuGetVersion StartOf(NuGetVersion version) =>
        version.Major > 0 ? new NuGetVersion(version.Major, 0, 0)
        : version.Minor > 0 ? new NuGetVersion(0, version.Minor, 0)
        : new NuGetVersion(0, 0, version.Patch);

    /// <summary>Whether the upgrade reaches a later line, so it may break. False when a version does not parse.</summary>
    public static bool IsCrossed(string fromVersion, string toVersion) =>
        ParseOrNull(fromVersion) is { } from && ParseOrNull(toVersion) is { } to && StartOf(to) > StartOf(from);

    /// <summary>The version, or null when it does not parse. A leading <c>v</c> is dropped.</summary>
    public static NuGetVersion? ParseOrNull(string version) =>
        NuGetVersion.TryParse(version.TrimStart('v', 'V'), out var parsed) ? parsed : null;
}
