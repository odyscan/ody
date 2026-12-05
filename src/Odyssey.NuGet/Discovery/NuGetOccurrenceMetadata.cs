using System.Text.Json.Nodes;
using Odyssey.Abstractions;

namespace Odyssey.NuGet.Discovery;

/// <summary>Builds and reads the <c>nuget</c> section of an occurrence's metadata.</summary>
public static class NuGetOccurrenceMetadata
{
    /// <summary>Returns <c>{ "nuget": { "tfm": [..] } }</c>, or null when there are no target frameworks.</summary>
    internal static JsonObject? Create(IReadOnlyList<string> targetFrameworks)
    {
        if (targetFrameworks.Count == 0)
            return null;

        return new JsonObject { [NuGetEcosystem.Key] = new JsonObject { ["tfm"] = ToTfmArray(targetFrameworks) } };
    }

    /// <summary>
    /// Returns a copy of <paramref name="metadata"/> with <c>nuget.tfm</c> set, keeping all other entries.
    /// The input is never changed, since the caller may still hold it.
    /// </summary>
    public static JsonObject WithTfms(JsonObject? metadata, IReadOnlyList<string> targetFrameworks)
    {
        var clone = metadata is null ? [] : (JsonObject)metadata.DeepClone();
        MetadataBag.GetOrCreateNamespace(clone, NuGetEcosystem.Key)["tfm"] = ToTfmArray(targetFrameworks);
        return clone;
    }

    private static JsonArray ToTfmArray(IReadOnlyList<string> targetFrameworks)
    {
        var tfm = new JsonArray();
        foreach (var targetFramework in targetFrameworks)
            tfm.Add(targetFramework);
        return tfm;
    }

    /// <summary>The strings in <c>nuget.tfm</c>; empty when there are none or <c>tfm</c> is not an array.</summary>
    public static IReadOnlyList<string> AllTfms(JsonObject? metadata) =>
        MetadataBag.ReadStringArray(metadata, NuGetEcosystem.Key, "tfm");

    internal static bool HasTfms(JsonObject? metadata) => AllTfms(metadata).Count > 0;
}
