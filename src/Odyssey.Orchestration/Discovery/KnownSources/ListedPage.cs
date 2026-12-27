using System.Text.Json.Serialization;

namespace Odyssey.Orchestration.Discovery.KnownSources;

/// <summary>An entry of <c>known-sources.json</c> for a package that ships several products of one changelog page.</summary>
internal sealed record ListedPage(
    [property: JsonPropertyName("page")] string Page,
    [property: JsonPropertyName("otherProducts")] IReadOnlyList<string> OtherProducts);
