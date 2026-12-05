using System.Text.Json;

namespace Odyssey.Npm;

internal static class JsonElementExtensions
{
    extension(JsonElement element)
    {
        /// <summary>The named property's value when it is a string, else null.</summary>
        public string? StringProperty(string name) =>
            element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
    }
}
