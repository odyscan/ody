using System.Text.Json.Nodes;
using Odyssey.Abstractions;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Where the registry stands on the versions a scan saw.</summary>
internal static class RegistryStandings
{
    /// <summary>
    /// Where the registry stands on each version this scan concluded on: what the detectors stated for the ones
    /// they returned, and <see cref="RegistryStanding.Removed"/>, over anything stated, for the ones they did not.
    /// </summary>
    /// <remarks>A detector that states no standing leaves its versions out, not <see cref="RegistryStanding.Offered"/>,
    /// so silence cannot retire a standing report.</remarks>
    public static IReadOnlyDictionary<string, RegistryStanding> Build(
        ScanResult scanResult,
        IReadOnlyDictionary<string, JsonObject?> candidateBags,
        IReadOnlyList<string> absent)
    {
        var standing = new Dictionary<string, RegistryStanding>(StringComparer.Ordinal);

        foreach (var delta in scanResult.Versions.Concat(scanResult.Backports))
            Record(delta.VersionString, delta.Metadata);

        foreach (var candidate in scanResult.RestatementCandidates)
            Record(candidate.Version, candidateBags[candidate.Version]);

        foreach (var version in absent)
            standing[version] = RegistryStanding.Removed;

        return standing;

        void Record(string version, JsonObject? metadata)
        {
            if (RegistryStandingBag.Of(metadata) is { } stated)
                standing[version] = stated;
        }
    }
}
