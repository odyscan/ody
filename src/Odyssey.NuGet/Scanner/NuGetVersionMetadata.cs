using System.Text.Json.Serialization;
using Odyssey.Abstractions;

namespace Odyssey.NuGet.Scanner;

/// <remarks>
/// It is also written as the <c>"nuget"</c> node of the version's metadata bag, with keys bound to
/// <see cref="NuGetVersionMetadataBag"/>'s constants so a rename here cannot move them. The version, date and
/// prerelease flag are not written: the bag sits on the version they describe. <c>listed</c> is ordered last,
/// where the bag has always written it.
/// </remarks>
public sealed record NuGetVersionMetadata(
    [property: JsonIgnore] string Version,
    [property: JsonIgnore] DateTime? PublishedAt,
    [property: JsonIgnore] bool IsPrerelease,
    [property: JsonPropertyName("listed"), JsonPropertyOrder(1)] bool IsListed,
    [property: JsonPropertyName(NuGetVersionMetadataBag.IsDeprecatedKey)] bool IsDeprecated,
    [property: JsonPropertyName(NuGetVersionMetadataBag.DeprecationMessageKey)] string? DeprecationMessage,
    [property: JsonPropertyName(NuGetVersionMetadataBag.AlternatePackageIdKey)] string AlternatePackageId,
    [property: JsonPropertyName(NuGetVersionMetadataBag.LicenseExpressionKey)] string? LicenseExpression,
    [property: JsonPropertyName(NuGetVersionMetadataBag.TargetFrameworksKey)] IReadOnlyList<string> TargetFrameworks,
    [property: JsonPropertyName(NuGetVersionMetadataBag.DependenciesKey)] IReadOnlyDictionary<string, IReadOnlyList<NuGetPackageDependency>> DependencyGroups
)
{
    [JsonIgnore]
    public string Homepage { get; init; } = string.Empty;

    /// <summary>"Deprecated: … — consider migrating to …", or null when the version is not deprecated.</summary>
    internal string? DeprecationLine()
    {
        if (!IsDeprecated)
            return null;

        var message = string.IsNullOrWhiteSpace(DeprecationMessage)
            ? "this version is no longer maintained"
            : DeprecationMessage;
        return string.IsNullOrEmpty(AlternatePackageId)
            ? $"Deprecated: {message}"
            : $"Deprecated: {message} — consider migrating to {AlternatePackageId}";
    }

    /// <summary>
    /// A copy with the author's free text cut to <see cref="MetadataBounds"/>, for the bag. The enricher reads
    /// the whole message.
    /// </summary>
    internal NuGetVersionMetadata Bounded() => this with
    {
        DeprecationMessage = DeprecationMessage?.Truncated(MetadataBounds.MaxDeprecationMessageLength),
        AlternatePackageId = AlternatePackageId.Truncated(MetadataBounds.MaxPackageIdLength),
        LicenseExpression = LicenseExpression?.Truncated(MetadataBounds.MaxLicenseLength),
    };
}
