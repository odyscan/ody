using System.Text.Json;

namespace Odyssey.Npm.Scanner;

internal sealed class NpmStringConverter : NpmLenientConverter<string>
{
    protected override string? Read(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
