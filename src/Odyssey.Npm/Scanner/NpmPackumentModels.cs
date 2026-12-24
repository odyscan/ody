using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Odyssey.Npm.Scanner;

// types: wire DTOs for the npm registry

/// <summary>
/// The full packument from <c>GET {registry}/{pkg}</c>: every version's metadata plus the <c>time</c> map.
/// </summary>
internal sealed class NpmFullPackument
{
    [JsonPropertyName("name"), JsonConverter(typeof(NpmStringConverter))]
    public string? Name { get; set; }

    [JsonPropertyName("description"), JsonConverter(typeof(NpmStringConverter))]
    public string? Description { get; set; }

    [JsonPropertyName("license"), JsonConverter(typeof(NpmLicenseConverter))]
    public string? License { get; set; }

    [JsonPropertyName("homepage"), JsonConverter(typeof(NpmStringConverter))]
    public string? Homepage { get; set; }

    [JsonPropertyName("repository")]
    public NpmRepository? Repository { get; set; }

    [JsonPropertyName("keywords"), JsonConverter(typeof(NpmKeywordsConverter))]
    public List<string>? Keywords { get; set; }

    [JsonPropertyName("maintainers"), JsonConverter(typeof(NpmPersonListConverter))]
    public List<NpmPerson>? Maintainers { get; set; }

    [JsonPropertyName("dist-tags"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? DistTags { get; set; }

    /// <summary>
    /// Version (plus "created" and "modified") to ISO-8601 time. An unpublished package adds an
    /// <c>unpublished</c> object, which the converter drops.
    /// </summary>
    [JsonPropertyName("time"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? Time { get; set; }

    /// <summary>
    /// Kept raw so a version the typed read refuses costs that version alone, not the whole packument. Read
    /// one through <see cref="ReadVersion"/>.
    /// </summary>
    [JsonPropertyName("versions")]
    public Dictionary<string, JsonElement>? Versions { get; set; }

    /// <summary>The version's document, or null when the packument does not list it or it cannot be read.</summary>
    public NpmVersionDocument? ReadVersion(string version, ILogger logger)
    {
        if (Versions?.TryGetValue(version, out var raw) != true)
            return null;

        try
        {
            return raw.Deserialize<NpmVersionDocument>(NpmSerializerOptions.Default)
                ?? throw new JsonException("The version entry is null.");
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "npm version '{PackageId}@{Version}' could not be read and is skipped.", Name, version);
            return null;
        }
    }
}

/// <summary>
/// The full packument read for its <c>time</c> map alone. Every other property is skipped unread, so an old
/// version's legacy shape (a <c>license</c> object, an <c>engines</c> array) cannot cost the dates.
/// </summary>
internal sealed class NpmPackumentTimes
{
    /// <summary>Version (plus "created" and "modified") to ISO-8601 time.</summary>
    [JsonPropertyName("time"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? Time { get; set; }
}

/// <summary>
/// The abbreviated packument, from <c>Accept: application/vnd.npm.install-v1+json</c>. Much smaller, but it
/// has no <c>time</c> map, so no publish dates.
/// </summary>
internal sealed class NpmAbbreviatedPackument
{
    [JsonPropertyName("name"), JsonConverter(typeof(NpmStringConverter))]
    public string? Name { get; set; }

    [JsonPropertyName("versions")]
    public Dictionary<string, NpmAbbreviatedVersionEntry>? Versions { get; set; }
}

internal sealed class NpmAbbreviatedVersionEntry
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("deprecated")]
    public string? Deprecated { get; set; }
}

/// <summary>One version's metadata, also served alone by <c>GET {registry}/{pkg}/{version}</c>.</summary>
internal sealed class NpmVersionDocument
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("deprecated")]
    public string? Deprecated { get; set; }

    /// <summary>The commit the version was published from, when npm ran in a git checkout.</summary>
    [JsonPropertyName("gitHead"), JsonConverter(typeof(NpmStringConverter))]
    public string? GitHead { get; set; }

    [JsonPropertyName("license"), JsonConverter(typeof(NpmLicenseConverter))]
    public string? License { get; set; }

    /// <summary>
    /// Kept raw: a map of strings on current packuments, but an array such as <c>["node >= 0.3.6"]</c> on old
    /// ones, so a typed read would fail the whole packument. Read it through <see cref="EngineRanges"/> or <see cref="EnginesForBag"/>.
    /// </summary>
    [JsonPropertyName("engines")]
    public JsonElement? Engines { get; set; }

    [JsonPropertyName("dependencies"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? Dependencies { get; set; }

    [JsonPropertyName("devDependencies"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? DevDependencies { get; set; }

    [JsonPropertyName("peerDependencies"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? PeerDependencies { get; set; }

    [JsonPropertyName("optionalDependencies"), JsonConverter(typeof(NpmStringMapConverter))]
    public Dictionary<string, string>? OptionalDependencies { get; set; }

    /// <summary>"module", "commonjs", or null (which means commonjs).</summary>
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    /// <summary>Raw JSON, since it has many shapes. Read it through <see cref="NpmImportPaths"/>.</summary>
    [JsonPropertyName("exports")]
    public JsonElement? Exports { get; set; }

    [JsonPropertyName("types")]
    public string? Types { get; set; }

    /// <summary>The older name for <c>types</c>.</summary>
    [JsonPropertyName("typings")]
    public string? Typings { get; set; }

    [JsonPropertyName("dist")]
    public NpmDistInfo? Dist { get; set; }

    /// <summary>The engines entries whose value is a string, or null when engines is not a map.</summary>
    public Dictionary<string, string>? EngineRanges() =>
        Engines is { } engines ? NpmStringMapConverter.StringEntries(engines) : null;

    /// <summary>
    /// Engines as the metadata bag stores them: string entries as given, and an empty array in place of any
    /// other value, or of an engines field that is not a map. The placeholder tells the report a constraint was
    /// declared but could not be read, where dropping it would turn the Node check off unseen.
    /// </summary>
    public JsonNode? EnginesForBag()
    {
        if (Engines is not { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } engines)
            return null;

        if (engines.ValueKind != JsonValueKind.Object)
            return new JsonArray();

        var stored = new JsonObject();
        foreach (var entry in engines.EnumerateObject())
        {
            stored[entry.Name] = entry.Value.ValueKind == JsonValueKind.String
                ? JsonValue.Create(entry.Value.GetString())
                : new JsonArray();
        }

        return stored;
    }
}

internal sealed class NpmDistInfo
{
    /// <summary>In bytes.</summary>
    [JsonPropertyName("unpackedSize")]
    public long? UnpackedSize { get; set; }
}

[JsonConverter(typeof(NpmRepositoryConverter))]
internal sealed record NpmRepository(string? Type, string? Url, string? Directory);

internal sealed record NpmPerson(string? Name, string? Email);
