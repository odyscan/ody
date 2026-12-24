using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Odyssey.Abstractions;

namespace Odyssey.Npm.Scanner;

/// <summary>One version's parsed metadata, written as the <c>"npm"</c> node of the version's metadata bag.</summary>
/// <remarks>
/// Keys that readers use are bound to <see cref="NpmVersionMetadataBag"/>'s constants, so renaming a property cannot
/// move the key. The parameter order is the bag's key order.
/// </remarks>
internal sealed record NpmVersionMetadata(
    [property: JsonPropertyName(NpmVersionMetadataBag.IsDeprecatedKey)] bool IsDeprecated,
    [property: JsonPropertyName(NpmVersionMetadataBag.DeprecationMessageKey)] string? DeprecationMessage,
    [property: JsonPropertyName(NpmVersionMetadataBag.LicenseKey)] string? License,
    [property: JsonPropertyName(NpmVersionMetadataBag.EnginesKey)] JsonNode? Engines,
    IReadOnlyDictionary<string, string>? Dependencies,
    [property: JsonPropertyName(NpmVersionMetadataBag.PeerDependenciesKey)] IReadOnlyDictionary<string, string>? PeerDependencies,
    IReadOnlyDictionary<string, string>? DevDependencies,
    IReadOnlyDictionary<string, string>? OptionalDependencies,
    [property: JsonPropertyName(NpmVersionMetadataBag.ModuleTypeKey)] string? ModuleType,
    [property: JsonPropertyName(NpmVersionMetadataBag.HasExportsMapKey)] bool HasExportsMap,
    [property: JsonPropertyName(NpmVersionMetadataBag.ImportPathsKey)] IReadOnlyList<string> ImportPaths,
    [property: JsonPropertyName(NpmVersionMetadataBag.HasTypesKey)] bool HasTypes,
    [property: JsonPropertyName(NpmVersionMetadataBag.UnpackedSizeKey)] long? UnpackedSize
)
{
    /// <summary>Maps one version document from a packument, npm's registry document for a package.</summary>
    public static NpmVersionMetadata From(NpmVersionDocument doc)
    {
        var isDeprecated = !string.IsNullOrEmpty(doc.Deprecated);
        var hasTypes = !string.IsNullOrEmpty(doc.Types) || !string.IsNullOrEmpty(doc.Typings);
        var hasExportsMap = doc.Exports.HasValue &&
                            doc.Exports.Value.ValueKind != JsonValueKind.Null &&
                            doc.Exports.Value.ValueKind != JsonValueKind.Undefined;

        return new NpmVersionMetadata(
            IsDeprecated: isDeprecated,
            DeprecationMessage: isDeprecated ? doc.Deprecated : null,
            License: doc.License,
            Engines: doc.EnginesForBag(),
            Dependencies: doc.Dependencies,
            DevDependencies: doc.DevDependencies,
            PeerDependencies: doc.PeerDependencies,
            OptionalDependencies: doc.OptionalDependencies,
            ModuleType: doc.Type,
            HasExportsMap: hasExportsMap,
            ImportPaths: NpmImportPaths.Read(doc.Exports),
            HasTypes: hasTypes,
            UnpackedSize: doc.Dist?.UnpackedSize
        );
    }

    /// <summary>A copy with the author's free text cut to <see cref="MetadataBounds"/>, for the bag.</summary>
    public NpmVersionMetadata Bounded() => this with
    {
        License = License?.Truncated(MetadataBounds.MaxLicenseLength),
        DeprecationMessage = DeprecationMessage?.Truncated(MetadataBounds.MaxDeprecationMessageLength),
    };
}
