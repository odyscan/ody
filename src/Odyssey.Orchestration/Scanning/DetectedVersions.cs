using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// What the detectors found, sorted for the scan. <c>New</c> (within the until bound) and <c>RestatementCandidates</c>
/// (flagged, not backports) are oldest first. <c>Backports</c> maps each to the version just below it among the
/// held ones and the backports; <c>DeferredBackports</c> were over this scan's limit. <c>ToEnrich</c> is the new
/// versions, then the backports oldest first, so the new ones spend the source budget first.
/// </summary>
internal sealed record DetectedVersions(
    IReadOnlyDictionary<string, VersionInfo> Unique,
    IReadOnlyList<string> New,
    int DroppedByUntil,
    IReadOnlyList<VersionInfo> RestatementCandidates,
    IReadOnlyDictionary<string, string> Backports,
    int DeferredBackports,
    IReadOnlyList<string> ToEnrich)
{
    /// <summary>Sorts the detected versions, after the resolvers ran, for <paramref name="request"/>.</summary>
    public static DetectedVersions From(IReadOnlyList<VersionInfo> resolved, ScanRequest request)
    {
        var unique = Deduplicate(resolved);
        var (newVersions, candidates) = Split(VersionNormalizer.Sort(unique.Keys), unique);
        var dropped = newVersions.RemoveAll(v => !request.IsWithinUntil(v));
        var (backports, deferred) = FindBackports(
            request, candidates.Select(c => c.Version).Where(request.IsWithinUntil));

        return new DetectedVersions(
            unique,
            newVersions,
            dropped,
            [.. candidates.Where(c => !backports.ContainsKey(c.Version))],
            backports,
            deferred,
            [.. newVersions, .. backports.Keys]);
    }

    /// <summary>
    /// Splits enriched deltas into new versions and backports, each backport directed to transition from the
    /// version just below it.
    /// </summary>
    public (IReadOnlyList<VersionDelta> New, IReadOnlyList<VersionDelta> Backports) SplitDeltas(
        IEnumerable<VersionDelta> deltas)
    {
        var isBackport = deltas.ToLookup(delta => Backports.ContainsKey(delta.VersionString));
        return (
            [.. isBackport[false]],
            [.. isBackport[true].Select(delta => delta with
            {
                TransitionDirective = TransitionDirective.From(Backports[delta.VersionString]),
            })]);
    }

    /// <summary>
    /// The detected versions keyed by version string. Of two with the same string, the first is kept,
    /// unless only a later one has a release date.
    /// </summary>
    private static Dictionary<string, VersionInfo> Deduplicate(IReadOnlyList<VersionInfo> versions)
    {
        var unique = new Dictionary<string, VersionInfo>(StringComparer.Ordinal);

        foreach (var version in versions)
        {
            if (!unique.TryGetValue(version.Version, out var existing)
                || (version.ReleasedAt.HasValue && !existing.ReleasedAt.HasValue))
            {
                unique[version.Version] = version;
            }
        }

        return unique;
    }

    /// <summary>Splits the sorted versions, in order, into new ones and the candidates the detectors flagged.</summary>
    /// <remarks>
    /// Read from <see cref="VersionInfo.IsRestatementCandidate"/>, not worked out again from
    /// <see cref="ScanRequest.AfterVersion"/>: a detector's rule need not be semver, and two owners of one rule
    /// end up disagreeing.
    /// </remarks>
    private static (List<string> New, List<VersionInfo> Candidates) Split(
        IReadOnlyList<string> sortedVersions,
        Dictionary<string, VersionInfo> detected)
    {
        var newVersions = new List<string>(sortedVersions.Count);
        var candidates = new List<VersionInfo>();

        foreach (var version in sortedVersions)
        {
            var info = detected[version];
            if (info.IsRestatementCandidate)
                candidates.Add(info);
            else
                newVersions.Add(version);
        }

        return (newVersions, candidates);
    }

    /// <summary>
    /// The backports among the candidates (<see cref="KnownVersionSetExtensions.BackportsAmong"/>) keyed to the
    /// version below each, and how many were over the limit.
    /// </summary>
    private static (OrderedDictionary<string, string> Below, int Deferred) FindBackports(
        ScanRequest request, IEnumerable<string> candidates)
    {
        var held = request.HeldVersions;
        var (picked, deferred) = held.BackportsAmong(candidates, request.IncludePrerelease);
        var below = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        if (picked.Count == 0)
            return (below, deferred);

        var isPicked = picked.ToHashSet(StringComparer.Ordinal);
        var ordered = VersionNormalizer.Sort([.. held, .. picked]);

        foreach (var (lower, version) in ordered.Zip(ordered.Skip(1)))
        {
            if (isPicked.Contains(version))
                below[version] = lower;
        }

        return (below, deferred);
    }
}
