using System.Text.Json.Serialization;

namespace Odyssey.Abstractions.Advisories;

// types: wire DTOs for the OSV API

/// <summary>Package identity for an OSV query.</summary>
public sealed record OsvPackage(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("ecosystem")] string Ecosystem);

/// <summary>A CVSS severity entry. <c>Score</c> is a vector or a number.</summary>
public sealed record OsvSeverity(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("score")] string Score);

public sealed record OsvAffected(
    [property: JsonPropertyName("ranges")] OsvRange[]? Ranges);

public sealed record OsvRange(
    [property: JsonPropertyName("events")] OsvEvent[]? Events);

public sealed record OsvEvent(
    [property: JsonPropertyName("introduced")] string? Introduced,
    [property: JsonPropertyName("fixed")] string? Fixed);
