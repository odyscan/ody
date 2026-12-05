using System.Text.Json;
using System.Text.Json.Serialization;

namespace Odyssey.Npm.Scanner;

internal abstract class NpmLenientConverter<T> : JsonConverter<T>
{
    public sealed override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        return Read(document.RootElement);
    }

    public sealed override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        throw new NotSupportedException();

    protected abstract T? Read(JsonElement element);
}
