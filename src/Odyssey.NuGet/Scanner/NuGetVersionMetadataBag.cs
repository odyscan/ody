using System.Text.Json.Nodes;
using NuGet.Frameworks;
using NuGet.Versioning;
using Odyssey.Abstractions;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Reads the <c>nuget</c> section of each <see cref="Abstractions.Scanner.VersionInfo"/>'s metadata. The
/// detector writes it with these same keys.
/// </summary>
public static class NuGetVersionMetadataBag
{
    public const string TargetFrameworksKey = "targetFrameworks";

    public const string IsDeprecatedKey = "isDeprecated";

    public const string DeprecationMessageKey = "deprecationMessage";

    internal const string AlternatePackageIdKey = "alternatePackageId";

    internal const string DependenciesKey = "dependencies";

    /// <summary>The SPDX license expression; null for a package with only a license URL.</summary>
    internal const string LicenseExpressionKey = "licenseExpression";

    internal static bool IsDeprecated(JsonObject? bag) => MetadataBag.ReadBool(bag, NuGetEcosystem.Key, IsDeprecatedKey) == true;

    internal static string? DeprecationMessage(JsonObject? bag) => MetadataBag.ReadString(bag, NuGetEcosystem.Key, DeprecationMessageKey);

    /// <summary>The package the registry suggests in place of a deprecated one, or empty.</summary>
    internal static string AlternatePackageId(JsonObject? bag) =>
        MetadataBag.ReadString(bag, NuGetEcosystem.Key, AlternatePackageIdKey) ?? string.Empty;

    internal static IReadOnlyList<string> Frameworks(JsonObject? bag) =>
        MetadataBag.ReadStringArray(bag, NuGetEcosystem.Key, TargetFrameworksKey);

    /// <summary>
    /// The lowest version each dependency accepts, by target framework and then package id. Unreadable dependencies are
    /// left out.
    /// </summary>
    internal static IReadOnlyDictionary<NuGetFramework, IReadOnlyDictionary<string, NuGetVersion>> DependencyMinimums(JsonObject? bag)
    {
        var groups = new Dictionary<NuGetFramework, IReadOnlyDictionary<string, NuGetVersion>>();
        if (bag?[NuGetEcosystem.Key] is JsonObject nuget && nuget[DependenciesKey] is JsonObject stored)
        {
            foreach (var (framework, group) in stored)
            {
                groups[NuGetFramework.Parse(framework)] = Minimums(group as JsonArray ?? []);
            }
        }

        return groups;
    }

    private static Dictionary<string, NuGetVersion> Minimums(JsonArray dependencies)
    {
        var minimums = new Dictionary<string, NuGetVersion>(StringComparer.OrdinalIgnoreCase);
        foreach (var dependency in dependencies.OfType<JsonObject>())
        {
            if (dependency["id"] is JsonValue idValue && idValue.TryGetValue<string>(out var id)
                && dependency["versionRange"] is JsonValue rangeValue && rangeValue.TryGetValue<string>(out var range)
                && VersionRange.TryParse(range, out var parsed) && parsed.MinVersion is { } minimum)
            {
                minimums[id] = minimum;
            }
        }

        return minimums;
    }

    internal static string? LicenseExpression(JsonObject? bag) => MetadataBag.ReadString(bag, NuGetEcosystem.Key, LicenseExpressionKey);
}
