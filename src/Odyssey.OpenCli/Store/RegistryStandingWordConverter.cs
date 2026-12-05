using System.Text.Json;
using System.Text.Json.Serialization;
using Odyssey.Abstractions;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// Stores a <see cref="RegistryStanding"/> as its word, and none as an empty word, the form rows already hold.
/// A stored word outside the closed set reads as none.
/// </summary>
internal sealed class RegistryStandingWordConverter : JsonConverter<RegistryStanding?>
{
    public override bool HandleNull => true;

    public override RegistryStanding? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.String => RegistryStanding.FromWord(reader.GetString()),
            _ => throw new JsonException($"A registry standing is stored as a string, not {reader.TokenType}."),
        };

    public override void Write(Utf8JsonWriter writer, RegistryStanding? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value?.Word ?? string.Empty);
}
