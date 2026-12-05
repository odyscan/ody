using System.Text.Json;

namespace Odyssey.Npm.Scanner;

internal sealed class NpmStringMapConverter : NpmLenientConverter<Dictionary<string, string>>
{
    protected override Dictionary<string, string>? Read(JsonElement map) => StringEntries(map);

    internal static Dictionary<string, string>? StringEntries(JsonElement map)
    {
        if (map.ValueKind != JsonValueKind.Object)
            return null;

        var entries = new Dictionary<string, string>();
        foreach (var entry in map.EnumerateObject())
        {
            if (entry.Value.ValueKind == JsonValueKind.String)
                entries[entry.Name] = entry.Value.GetString()!;
        }

        return entries;
    }
}
