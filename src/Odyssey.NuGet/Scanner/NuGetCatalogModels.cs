using System.Text.Json.Serialization;

namespace Odyssey.NuGet.Scanner;

// types: wire DTOs for the NuGet catalog

internal sealed class RegistrationLeafResponse
{
    [JsonPropertyName("catalogEntry")]
    public string? CatalogEntry { get; init; }
}

internal sealed class CatalogEntryResponse
{
    [JsonPropertyName("releaseNotes")]
    public string? ReleaseNotes { get; init; }
}
