using System.Text.Json.Nodes;
using NuGet.Frameworks;
using NuGet.Versioning;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Compares NuGet registry metadata between a change report's two ends. A dropped target framework is breaking when
/// the upgrade crosses a release line, and a compatibility note otherwise, like new dependency majors and the
/// target's deprecation.
/// </summary>
public sealed class NuGetVersionMetadataComparer : IVersionMetadataComparer
{
    /// <inheritdoc />
    public string Ecosystem => NuGetEcosystem.Key;

    /// <inheritdoc />
    /// <remarks>Every bag the NuGet detector writes is whole.</remarks>
    public bool CanCompare(JsonObject? bag) => bag is not null;

    /// <inheritdoc />
    public VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(target);

        var licenseChange = LicenseChange.Between(
            NuGetVersionMetadataBag.LicenseExpression(baseline.Bag), NuGetVersionMetadataBag.LicenseExpression(target.Bag));

        List<string> breaking = [];
        List<string> notes = DeprecationNote(target) is { } note ? [note] : [];
        if (DroppedFrameworks(baseline.Bag, target.Bag) is { } dropped)
            (ReleaseLine.IsCrossed(baseline.Version, target.Version) ? breaking : notes).Add(dropped);
        if (NewDependencyMajors(baseline.Bag, target.Bag) is { } dependencies)
            notes.Add(dependencies);

        return new VersionMetadataComparison(breaking, licenseChange, notes);
    }

    /// <inheritdoc />
    public string? DeprecationNote(VersionMetadata version) =>
        NuGetVersionMetadataBag.IsDeprecated(version.Bag)
            ? VersionMetadataComparison.DeprecationNote(version.Version, NuGetVersionMetadataBag.DeprecationMessage(version.Bag), NuGetVersionMetadataBag.AlternatePackageId(version.Bag))
            : null;

    /// <summary>
    /// The frameworks that could use the baseline and cannot use the target. One the target covers, such as net5.0 by
    /// netstandard2.0, is not dropped. A package that declares no framework, or any, is not judged.
    /// </summary>
    private static string? DroppedFrameworks(JsonObject? baseline, JsonObject? target)
    {
        var supported = Frameworks(target);
        if (supported.Length == 0 || supported.Any(framework => !framework.IsSpecificFramework))
            return null;

        string[] dropped = [.. Frameworks(baseline)
            .Where(framework => framework is { IsSpecificFramework: true, IsPCL: false }
                && !supported.Any(remaining => DefaultCompatibilityProvider.Instance.IsCompatible(framework, remaining)))
            .Select(framework => framework.GetShortFolderName())];
        return dropped.Length == 0
            ? null
            : $"No longer supports these target frameworks: {VersionMetadataComparison.Listed(dropped)}. "
                + $"Supported now: {VersionMetadataComparison.Listed([.. supported.Select(framework => framework.GetShortFolderName())])}.";
    }

    private static NuGetFramework[] Frameworks(JsonObject? bag) =>
        [.. NuGetVersionMetadataBag.Frameworks(bag).Select(NuGetFramework.Parse)];

    /// <summary>
    /// Compared per target framework, since a package often needs another major on each. A framework new in the target
    /// is compared with the one its projects used before. A package is listed once, with its lowest old version.
    /// </summary>
    private static string? NewDependencyMajors(JsonObject? baseline, JsonObject? target)
    {
        var before = NuGetVersionMetadataBag.DependencyMinimums(baseline);
        var reducer = new FrameworkReducer();
        string[] raised = [.. NuGetVersionMetadataBag.DependencyMinimums(target)
            .SelectMany(group => reducer.GetNearest(group.Key, before.Keys) is { } nearest
                ? RaisedMajors(before[nearest], group.Value)
                : [])
            .GroupBy(raise => raise.Id, StringComparer.OrdinalIgnoreCase)
            .Select(raises => raises.MinBy(raise => raise.From)!)
            .Select(raise => $"{raise.Id} {raise.To} (was {raise.From})")];
        return raised.Length == 0
            ? null
            : $"Needs a new major (or 0.x minor) version of these dependencies: {VersionMetadataComparison.Listed(raised)}.";
    }

    private static IEnumerable<RaisedDependency> RaisedMajors(
        IReadOnlyDictionary<string, NuGetVersion> before, IReadOnlyDictionary<string, NuGetVersion> now)
    {
        foreach (var (id, to) in now)
        {
            if (before.TryGetValue(id, out var from) && ReleaseLine.StartOf(to) > ReleaseLine.StartOf(from))
                yield return new RaisedDependency(id, from, to);
        }
    }

    private sealed record RaisedDependency(string Id, NuGetVersion From, NuGetVersion To);
}
