using System.Text.Json;
using System.Text.Json.Serialization;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// The protocol lets <c>authors</c> and <c>tags</c> be one string or an array of them; either reads as a
/// list, and the caller splits a single string the way the nuspec wrote it.
/// </summary>
internal sealed class StringOrArrayConverter : JsonConverter<List<string>>
{
    public override bool HandleNull => true;

    public override List<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => [reader.GetString()!],
            JsonTokenType.StartArray => JsonSerializer.Deserialize<List<string?>>(ref reader, options)!
                .OfType<string>()
                .ToList(),
            _ => SkipAndReturnEmpty(ref reader),
        };

    public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options);

    private static List<string> SkipAndReturnEmpty(ref Utf8JsonReader reader)
    {
        reader.Skip();
        return [];
    }
}
