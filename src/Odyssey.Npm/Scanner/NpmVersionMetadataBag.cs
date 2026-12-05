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

    internal static bool IsDeprecated(JsonObject? bag) => MetadataBag.ReadBool(bag, NpmEcosystem.Key, IsDeprecatedKey) == true;

    internal static string? DeprecationMessage(JsonObject? bag) => MetadataBag.ReadString(bag, NpmEcosystem.Key, DeprecationMessageKey);

    internal static string? License(JsonObject? bag) => MetadataBag.ReadString(bag, NpmEcosystem.Key, LicenseKey);

    /// <summary>Whether the version is an ES module package (<c>"type": "module"</c>).</summary>
    internal static bool IsEsModule(JsonObject? bag) => MetadataBag.ReadString(bag, NpmEcosystem.Key, ModuleTypeKey) == "module";

    internal static bool HasTypes(JsonObject? bag) => MetadataBag.ReadBool(bag, NpmEcosystem.Key, HasTypesKey) == true;

    /// <summary>The unpacked install size in bytes, or null when the registry did not state it.</summary>
    internal static long? UnpackedSize(JsonObject? bag) => MetadataBag.ReadLong(bag, NpmEcosystem.Key, UnpackedSizeKey);
}
