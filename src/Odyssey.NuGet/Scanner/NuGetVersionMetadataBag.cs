using System.Text.Json.Nodes;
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

    /// <summary>The SPDX license expression; null for a package with only a license URL.</summary>
    internal const string LicenseExpressionKey = "licenseExpression";

    internal static bool IsDeprecated(JsonObject? bag) => MetadataBag.ReadBool(bag, NuGetEcosystem.Key, IsDeprecatedKey) == true;

    internal static string? DeprecationMessage(JsonObject? bag) => MetadataBag.ReadString(bag, NuGetEcosystem.Key, DeprecationMessageKey);

    internal static string? LicenseExpression(JsonObject? bag) => MetadataBag.ReadString(bag, NuGetEcosystem.Key, LicenseExpressionKey);
}
