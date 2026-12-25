using System.Text.Json.Serialization;

namespace Odyssey.NuGet.Scanner;

// types: wire DTOs for the NuGet V3 protocol

internal sealed class ServiceIndexDocument
{
    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("resources")]
    public List<ServiceIndexResource>? Resources { get; init; }
}

internal sealed class ServiceIndexResource
{
    [JsonPropertyName("@id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>The protocol lets <c>@type</c> be one type or an array of them.</summary>
    [JsonPropertyName("@type")]
    [JsonConverter(typeof(StringOrArrayConverter))]
    public List<string> Types { get; init; } = [];
}

internal sealed class RegistrationIndex
{
    [JsonPropertyName("items")]
    public List<RegistrationPage>? Items { get; init; }
}

/// <summary>A registration page. <see cref="Items"/> is null when the page is not inlined in its index.</summary>
internal sealed class RegistrationPage
{
    [JsonPropertyName("@id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("items")]
    public List<RegistrationLeaf>? Items { get; init; }

    /// <summary>The lowest version on the page.</summary>
    [JsonPropertyName("lower")]
    public string? Lower { get; init; }

    /// <summary>The highest version on the page.</summary>
    [JsonPropertyName("upper")]
    public string? Upper { get; init; }
}

internal sealed class RegistrationLeaf
{
    [JsonPropertyName("catalogEntry")]
    public RegistrationCatalogEntry? CatalogEntry { get; init; }
}

internal sealed class RegistrationCatalogEntry
{
    /// <summary>Where the whole entry is, with the release notes this summary leaves out.</summary>
    [JsonPropertyName("@id")]
    public string? Url { get; init; }

    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("published")]
    public DateTimeOffset? Published { get; init; }

    /// <summary>Absent means listed, per the protocol.</summary>
    [JsonPropertyName("listed")]
    public bool? Listed { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("authors")]
    [JsonConverter(typeof(StringOrArrayConverter))]
    public List<string> Authors { get; init; } = [];

    [JsonPropertyName("tags")]
    [JsonConverter(typeof(StringOrArrayConverter))]
    public List<string> Tags { get; init; } = [];

    [JsonPropertyName("iconUrl")]
    public string? IconUrl { get; init; }

    [JsonPropertyName("projectUrl")]
    public string? ProjectUrl { get; init; }

    [JsonPropertyName("licenseExpression")]
    public string? LicenseExpression { get; init; }

    [JsonPropertyName("deprecation")]
    public RegistrationDeprecation? Deprecation { get; init; }

    [JsonPropertyName("dependencyGroups")]
    public List<RegistrationDependencyGroup>? DependencyGroups { get; init; }
}

internal sealed class RegistrationDeprecation
{
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("alternatePackage")]
    public RegistrationAlternatePackage? AlternatePackage { get; init; }
}

internal sealed class RegistrationAlternatePackage
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;
}

internal sealed class RegistrationDependencyGroup
{
    /// <summary>Absent means the group applies to any framework.</summary>
    [JsonPropertyName("targetFramework")]
    public string? TargetFramework { get; init; }

    [JsonPropertyName("dependencies")]
    public List<RegistrationDependency>? Dependencies { get; init; }
}

internal sealed class RegistrationDependency
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Absent means any version.</summary>
    [JsonPropertyName("range")]
    public string? Range { get; init; }
}

internal sealed class SearchResponse
{
    [JsonPropertyName("data")]
    public List<SearchResult>? Data { get; init; }
}

internal sealed class SearchResult
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("authors")]
    [JsonConverter(typeof(StringOrArrayConverter))]
    public List<string> Authors { get; init; } = [];

    [JsonPropertyName("tags")]
    [JsonConverter(typeof(StringOrArrayConverter))]
    public List<string> Tags { get; init; } = [];

    [JsonPropertyName("iconUrl")]
    public string? IconUrl { get; init; }

    [JsonPropertyName("projectUrl")]
    public string? ProjectUrl { get; init; }

    [JsonPropertyName("totalDownloads")]
    public long? TotalDownloads { get; init; }
}
