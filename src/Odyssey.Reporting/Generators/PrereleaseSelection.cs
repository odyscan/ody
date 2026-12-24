using NuGet.Versioning;
using Odyssey.Abstractions.Versioning;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Generators;

/// <summary>Which prereleases may hold breaking changes that the notes of the stable versions leave out.</summary>
public static class PrereleaseSelection
{
    /// <summary>The most prereleases read for one release line; some packages publish hundreds.</summary>
    private const int MaxPerLine = 50;

    /// <summary>
    /// The prereleases to read, oldest first, by the version they led to: the first stable version in the report of
    /// each release line the upgrade crosses, when its notes list no breaking change.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ByStableVersion(
        ReportRequest request, IEnumerable<string> prereleases)
    {
        if (ReleaseLine.ParseOrNull(request.FromVersion) is not { } from)
        {
            return new Dictionary<string, IReadOnlyList<string>>();
        }

        var fromLine = ReleaseLine.StartOf(from);
        var prereleasesByLine = Parsed(prereleases, p => p)
            .Where(p => p.Version.IsPrerelease)
            .ToLookup(p => ReleaseLine.StartOf(p.Version));

        return Parsed(request.VersionChangelogs, c => c.VersionString)
            .Where(c => !c.Version.IsPrerelease)
            .GroupBy(c => ReleaseLine.StartOf(c.Version))
            .Where(line => line.Key > fromLine)
            .Select(line => (Line: line.Key, FirstStable: line.MinBy(c => c.Version)))
            .Where(l => l.FirstStable.Item.Classify().BreakingChanges.Length == 0)
            .Select(l => (
                l.FirstStable.Item.VersionString,
                Prereleases: NewestBefore(l.FirstStable.Version, prereleasesByLine[l.Line])))
            .Where(l => l.Prereleases.Count > 0)
            .ToDictionary(l => l.VersionString, l => l.Prereleases, StringComparer.Ordinal);
    }

    private static IReadOnlyList<string> NewestBefore(
        NuGetVersion stable, IEnumerable<(string Item, NuGetVersion Version)> prereleases) =>
        [.. prereleases.Where(p => p.Version < stable).OrderBy(p => p.Version).TakeLast(MaxPerLine).Select(p => p.Item)];

    private static IEnumerable<(T Item, NuGetVersion Version)> Parsed<T>(IEnumerable<T> items, Func<T, string> versionOf) =>
        items
            .Select(item => (Item: item, Version: ReleaseLine.ParseOrNull(versionOf(item))))
            .Where(v => v.Version is not null)
            .Select(v => (v.Item, v.Version!));
}
