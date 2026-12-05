using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Npm.Scanner;

internal sealed partial class NpmVersionDetector
{
    private async Task<VersionDetection> RunIncrementalScanAsync(
        SourceDescriptor source,
        ScanContext context,
        CancellationToken cancellationToken)
    {
        var abbr = await registryClient.GetAbbreviatedPackumentAsync(
            source.Url, source.PackageId!, source.Credential, cancellationToken);

        if (abbr is null)
            return LogNotFound(source);

        var aboveTheFloor = VersionNormalizer.NewerThan(
            abbr.Versions?.Keys ?? Enumerable.Empty<string>(), v => v, context.AfterVersion);
        var isAboveTheFloor = aboveTheFloor.ToHashSet(StringComparer.Ordinal);

        var newVersionStrings = context.IncludePrerelease
            ? aboveTheFloor
            : [.. aboveTheFloor.Where(v => !VersionNormalizer.IsPrerelease(v))];

        var awaited = VersionsNeedingWholeDocument(abbr, isAboveTheFloor, context);
        var (results, wholeCandidates, dropped, timeMap) =
            await FetchAndSortAsync(source, newVersionStrings, awaited, cancellationToken);

        var newCount = results.Count;
        results.AddRange(RestatementCandidates(abbr, isAboveTheFloor, timeMap)
            .Select(candidate => wholeCandidates.GetValueOrDefault(candidate.Version) ?? candidate));

        LogIncrementalScan(source, context, newCount, results.Count - newCount);
        return new VersionDetection(results, Enumerated: context.IncludePrerelease && !dropped);
    }

    private VersionDetection LogNotFound(SourceDescriptor source)
    {
        logger.LogDebug(
            "Package '{PackageId}' not found at '{RegistryUrl}' (incremental scan, 404).",
            source.PackageId, source.SafeUrl);
        return VersionDetection.None;
    }

    private void LogIncrementalScan(SourceDescriptor source, ScanContext context, int newCount, int candidateCount) =>
        logger.LogInformation(
            "Incremental scan found {Count} new or changed npm versions for '{PackageId}' and kept " +
            "{CandidateCount} to restate (after '{AfterVersion}', prereleases {Prerelease}).",
            newCount, source.PackageId, candidateCount, context.AfterVersion,
            context.IncludePrerelease ? "included" : "excluded");

    /// <summary>Fetches and sorts the new and awaited version documents, reading publish times alongside.</summary>
    private async Task<(List<VersionInfo> Results, Dictionary<string, VersionInfo> Whole, bool Dropped,
        Dictionary<string, string>? TimeMap)> FetchAndSortAsync(
        SourceDescriptor source,
        IReadOnlyList<string> newVersionStrings,
        HashSet<string> awaited,
        CancellationToken cancellationToken)
    {
        var nothingToDate = newVersionStrings.Count + awaited.Count == 0;
        var publishTimes = nothingToDate
            ? Task.FromResult<Dictionary<string, string>?>(null)
            : ReadPublishTimesAsync(source, cancellationToken);
        var versionResults = await FetchVersionDocumentsAsync(
            source, newVersionStrings.Concat(awaited), awaited, cancellationToken);
        var timeMap = await publishTimes;
        var (results, wholeCandidates, dropped) = SortFetched(source, versionResults, awaited, timeMap);
        return (results, wholeCandidates, dropped, timeMap);
    }

    private (List<VersionInfo> Results, Dictionary<string, VersionInfo> Whole, bool Dropped) SortFetched(
        SourceDescriptor source,
        (string Version, NpmVersionDocument? Doc, bool Error)[] fetched,
        HashSet<string> awaited,
        Dictionary<string, string>? timeMap)
    {
        var results = new List<VersionInfo>(fetched.Length);
        var wholeCandidates = new Dictionary<string, VersionInfo>(StringComparer.Ordinal);
        var dropped = false;

        foreach (var (version, doc, error) in fetched)
        {
            if (awaited.Contains(version))
            {
                if (WholeCandidate(source, version, doc, timeMap) is { } whole)
                    wholeCandidates[version] = whole;
            }
            else if (error || doc is null)
            {
                logger.LogWarning(
                    "Version metadata not found for '{PackageId}@{Version}'; skipping it.",
                    source.PackageId, version);
                dropped = true;
            }
            else
            {
                var publishedAt = ParseTimestamp(timeMap, version);
                results.Add(new VersionInfo(version, publishedAt, SerializeMetadata(NpmVersionMetadata.From(doc))));
            }
        }

        return (results, wholeCandidates, dropped);
    }

    private VersionInfo? WholeCandidate(
        SourceDescriptor source,
        string version,
        NpmVersionDocument? doc,
        Dictionary<string, string>? timeMap)
    {
        if (doc is null)
        {
            logger.LogWarning(
                "Version metadata not found for '{PackageId}@{Version}'; its restatement will have less detail.",
                source.PackageId, version);
            return null;
        }

        var awaitedAt = ParseTimestamp(timeMap, version);
        return new VersionInfo(
            version,
            awaitedAt,
            SerializeMetadata(NpmVersionMetadata.From(doc)),
            IsRestatementCandidate: true);
    }

    private static HashSet<string> VersionsNeedingWholeDocument(
        NpmAbbreviatedPackument abbr,
        IReadOnlySet<string> isAboveTheFloor,
        ScanContext context)
    {
        var awaited = context.VersionsAwaitingMetadata
            .Where(v => abbr.Versions?.ContainsKey(v) == true && !isAboveTheFloor.Contains(v))
            .ToHashSet(StringComparer.Ordinal);

        var (backports, _) = context.HeldVersions.BackportsAmong(
            (abbr.Versions?.Keys ?? Enumerable.Empty<string>()).Where(v => !isAboveTheFloor.Contains(v)),
            context.IncludePrerelease);
        awaited.UnionWith(backports);
        return awaited;
    }

    /// <summary>Listed versions with no fetched document, restated from the abbreviated packument.</summary>
    /// <remarks>
    /// The bag holds only deprecation, the one thing the abbreviated entry says; bags merge per key, so the other keys
    /// keep what an earlier scan read. Both deprecation keys are written even when null, to clear an old message.
    /// Prereleases stay: dropping them would freeze a known prerelease's metadata.
    /// </remarks>
    private static IEnumerable<VersionInfo> RestatementCandidates(
        NpmAbbreviatedPackument abbr,
        IReadOnlySet<string> isAboveTheFloor,
        Dictionary<string, string>? timeMap)
    {
        if (abbr.Versions is not { Count: > 0 } versions)
            return [];

        return versions
            .Where(entry => !isAboveTheFloor.Contains(entry.Key))
            .Select(entry => new VersionInfo(
                entry.Key,
                ParseTimestamp(timeMap, entry.Key),
                SerializeDeprecation(entry.Value.Deprecated),
                IsRestatementCandidate: true));
    }
}
