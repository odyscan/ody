using System.Text.Json;
using System.Text.Json.Serialization;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The options every JSON column in the workspace database is written and read with. Enums are stored
/// as names.
/// </summary>
internal static class StoreJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };
}
