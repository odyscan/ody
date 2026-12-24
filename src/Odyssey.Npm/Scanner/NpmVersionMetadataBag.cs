using System.Text.Json.Nodes;
using Odyssey.Abstractions;

namespace Odyssey.Npm.Scanner;

/// <summary>
/// Reads the <c>npm</c> metadata bag that <see cref="NpmVersionDetector"/> writes on each
/// <see cref="Abstractions.Scanner.VersionInfo"/>. The writer binds its properties to these constants, so renaming
/// a property cannot change the keys readers use.
/// </summary>
public static class NpmVersionMetadataBag
{
    public const string EnginesKey = "engines";

    /// <summary>The <c>engines</c> entry for the supported Node range.</summary>
    public const string NodeEngineKey = "node";

    internal const string IsDeprecatedKey = "isDeprecated";

    internal const string DeprecationMessageKey = "deprecationMessage";

    internal const string LicenseKey = "license";

    /// <summary>The <c>package.json</c> <c>type</c> field; absent means CommonJS.</summary>
    internal const string ModuleTypeKey = "moduleType";

    internal const string PeerDependenciesKey = "peerDependencies";

    internal const string HasExportsMapKey = "hasExportsMap";

    /// <summary>
    /// The paths <see cref="NpmImportPaths"/> read. Never null, since a merge skips a null on a bag without the key,
    /// and the version would be fetched again on every scan. Empty beside a map means they are not known.
    /// </summary>
    internal const string ImportPathsKey = "importPaths";

    /// <summary>Written only from a fetched version document, so it also marks a complete bag.</summary>
    internal const string HasTypesKey = "hasTypes";

    /// <summary>In bytes.</summary>
    internal const string UnpackedSizeKey = "unpackedSize";

    /// <summary>
    /// Whether the bag holds the version document's data, not only the deprecation restated from the
    /// abbreviated packument. Other entries mean nothing without it: no <c>moduleType</c> means CommonJS only
    /// when the document was read.
    /// </summary>
    internal static bool IsComplete(JsonObject? bag) => MetadataBag.ReadBool(bag, NpmEcosystem.Key, HasTypesKey) is not null;

    /// <summary>Whether the bag was written since import paths are read; an older one is fetched once more.</summary>
    internal static bool HasImportPaths(JsonObject? bag) => bag?[NpmEcosystem.Key] is JsonObject npm && npm[ImportPathsKey] is JsonArray;

    internal static IReadOnlyList<string> ImportPaths(JsonObject? bag) => MetadataBag.ReadStringArray(bag, NpmEcosystem.Key, ImportPathsKey);

    /// <summary>Whether the version has an <c>exports</c> map, or null when the bag does not say.</summary>
    internal static bool? HasExportsMap(JsonObject? bag) => MetadataBag.ReadBool(bag, NpmEcosystem.Key, HasExportsMapKey);

    /// <summary>Whether the version states a Node range, readable or not.</summary>
    internal static bool HasNodeRange(JsonObject? bag) =>
        bag?[NpmEcosystem.Key]?[EnginesKey] is { } engines && (engines is not JsonObject map || map.ContainsKey(NodeEngineKey));

    /// <summary>The string entries of a map such as <c>engines</c>, by name; empty when it is missing or not a map.</summary>
    internal static IReadOnlyDictionary<string, string> Ranges(JsonObject? bag, string key) =>
        bag?[NpmEcosystem.Key] is JsonObject npm && npm[key] is JsonObject ranges
            ? ranges.Where(range => range.Value is JsonValue value && value.TryGetValue<string>(out _))
                .ToDictionary(range => range.Key, range => range.Value!.GetValue<string>(), StringComparer.Ordinal)
            : new Dictionary<string, string>();

    internal static bool IsDeprecated(JsonObject? bag) => MetadataBag.ReadBool(bag, NpmEcosystem.Key, IsDeprecatedKey) == true;

    internal static string? DeprecationMessage(JsonObject? bag) => MetadataBag.ReadString(bag, NpmEcosystem.Key, DeprecationMessageKey);

    internal static string? License(JsonObject? bag) => MetadataBag.ReadString(bag, NpmEcosystem.Key, LicenseKey);

    /// <summary>Whether the version is an ES module package (<c>"type": "module"</c>).</summary>
    internal static bool IsEsModule(JsonObject? bag) => MetadataBag.ReadString(bag, NpmEcosystem.Key, ModuleTypeKey) == "module";

    internal static bool HasTypes(JsonObject? bag) => MetadataBag.ReadBool(bag, NpmEcosystem.Key, HasTypesKey) == true;

    /// <summary>The unpacked install size in bytes, or null when the registry did not state it.</summary>
    internal static long? UnpackedSize(JsonObject? bag) => MetadataBag.ReadLong(bag, NpmEcosystem.Key, UnpackedSizeKey);
}
