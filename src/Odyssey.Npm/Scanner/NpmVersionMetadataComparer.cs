using System.Globalization;
using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Npm.Scanner;

/// <summary>
/// Compares npm registry metadata between a change report's two ends. A switch from CommonJS to ES modules and a
/// removed import path are breaking. A higher Node minimum and a dropped peer major are breaking only when the
/// upgrade crosses a release line, and compatibility notes otherwise, like the rest.
/// </summary>
public sealed class NpmVersionMetadataComparer : IVersionMetadataComparer
{
    private const long NotableGrowthBytes = 1_000_000;
    private const double NotableGrowthRatio = 0.5;

    private static readonly Version AnyVersion = new(0, 0, 0);

    public string Ecosystem => NpmEcosystem.Key;

    public bool CanCompare(JsonObject? bag) => NpmVersionMetadataBag.IsComplete(bag) && NpmVersionMetadataBag.HasImportPaths(bag);

    public VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(target);

        string[] deprecation = DeprecationNote(target) is { } note ? [note] : [];
        if (!NpmVersionMetadataBag.IsComplete(baseline.Bag) || !NpmVersionMetadataBag.IsComplete(target.Bag))
            return new VersionMetadataComparison([], null, deprecation);

        string[] requirements = [.. RaisedRequirements(baseline.Bag, target.Bag)];
        var mayBreak = ReleaseLine.IsCrossed(baseline.Version, target.Version);
        return new VersionMetadataComparison(
            [.. ImportChanges(baseline.Bag, target.Bag), .. mayBreak ? requirements : []],
            LicenseChange.Between(NpmVersionMetadataBag.License(baseline.Bag), NpmVersionMetadataBag.License(target.Bag)),
            [.. deprecation, .. mayBreak ? [] : requirements, .. ContentNotes(baseline, target)]);
    }

    /// <summary>Imports that worked with the baseline and fail with the target.</summary>
    private static IEnumerable<string> ImportChanges(JsonObject? baseline, JsonObject? target)
    {
        if (!NpmVersionMetadataBag.IsEsModule(baseline) && NpmVersionMetadataBag.IsEsModule(target))
            yield return "Switches from CommonJS to ES modules (\"type\": \"module\"); require() of this package fails.";

        var removed = NpmImportPaths.Removed(NpmVersionMetadataBag.ImportPaths(baseline), NpmVersionMetadataBag.ImportPaths(target));
        if (removed.Count > 0)
            yield return $"Removes these import paths from the package's \"exports\" map: {VersionMetadataComparison.Listed(removed)}.";
    }

    private static IEnumerable<string> ContentNotes(VersionMetadata baseline, VersionMetadata target)
    {
        if (NpmVersionMetadataBag.HasExportsMap(baseline.Bag) == false && NpmVersionMetadataBag.HasExportsMap(target.Bag) == true)
            yield return $"{target.Version} has an \"exports\" map now, so files the map does not list can no longer be imported.";

        if (NpmVersionMetadataBag.HasTypes(baseline.Bag) && !NpmVersionMetadataBag.HasTypes(target.Bag))
            yield return $"{target.Version} no longer ships the TypeScript type definitions {baseline.Version} shipped.";

        if (SizeGrowthNote(NpmVersionMetadataBag.UnpackedSize(baseline.Bag), NpmVersionMetadataBag.UnpackedSize(target.Bag)) is { } sizeNote)
            yield return sizeNote;
    }

    public string? DeprecationNote(VersionMetadata version) =>
        NpmVersionMetadataBag.IsDeprecated(version.Bag)
            ? VersionMetadataComparison.DeprecationNote(version.Version, NpmVersionMetadataBag.DeprecationMessage(version.Bag))
            : null;

    private static IEnumerable<string> RaisedRequirements(JsonObject? baseline, JsonObject? target)
    {
        if (NodeRange(target) is { } node)
        {
            if (!NpmVersionMetadataBag.HasNodeRange(baseline) && node.Lowest > AnyVersion)
                yield return $"Needs Node.js {node} (none stated before).";
            else if (NodeRange(baseline) is { } before && node.Lowest > before.Lowest)
                yield return $"Needs Node.js {node} (was {before}).";
        }

        string[] peers = [.. ChangedRanges(baseline, target, NpmVersionMetadataBag.PeerDependenciesKey)
            .Where(range => range.To.DropsAMajorOf(range.From))
            .Select(range => $"{range.Name} {range.To} (was {range.From})")];
        if (peers.Length > 0)
            yield return $"Drops a major version of these peer dependencies: {VersionMetadataComparison.Listed(peers)}.";
    }

    private static NpmRange? NodeRange(JsonObject? bag) =>
        NpmVersionMetadataBag.Ranges(bag, NpmVersionMetadataBag.EnginesKey).TryGetValue(NpmVersionMetadataBag.NodeEngineKey, out var text)
            ? NpmRange.Parse(text)
            : null;

    /// <summary>The entries of a map of ranges that both versions have and ody can read.</summary>
    private static IEnumerable<ChangedRange> ChangedRanges(JsonObject? baseline, JsonObject? target, string key)
    {
        var targetRanges = NpmVersionMetadataBag.Ranges(target, key);
        foreach (var (name, text) in NpmVersionMetadataBag.Ranges(baseline, key))
        {
            if (targetRanges.TryGetValue(name, out var targetText)
                && NpmRange.Parse(text) is { } from
                && NpmRange.Parse(targetText) is { } to)
            {
                yield return new ChangedRange(name, from, to);
            }
        }
    }

    private sealed record ChangedRange(string Name, NpmRange From, NpmRange To);

    private static string? SizeGrowthNote(long? from, long? to)
    {
        if (from is not { } fromBytes || to is not { } toBytes)
            return null;

        var growth = toBytes - fromBytes;
        var ratio = fromBytes > 0 ? (double)growth / fromBytes : 0;
        if (growth <= NotableGrowthBytes && ratio <= NotableGrowthRatio)
            return null;

        var percent = fromBytes > 0 ? string.Create(CultureInfo.InvariantCulture, $" (+{ratio * 100:0}%)") : string.Empty;
        return $"Install size grows from {FormatSize(fromBytes)} to {FormatSize(toBytes)}{percent}.";
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1_000_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000_000d:0.#} MB")
        : bytes >= 1_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000d:0.#} kB")
        : $"{bytes} B";
}
