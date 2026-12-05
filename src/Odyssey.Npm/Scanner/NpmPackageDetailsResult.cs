namespace Odyssey.Npm.Scanner;

/// <summary>Full metadata for a single npm package, sourced from the registry packument.</summary>
public sealed record NpmPackageDetailsResult(
    string PackageId,
    string? Scope,
    string? Description,
    string? Version,
    string? License,
    IReadOnlyList<string> Keywords,
    string? Author,
    string? HomepageUrl,
    string? RepositoryUrl,
    string? RepositoryType,
    string? NpmUrl,
    IReadOnlyDictionary<string, string>? Engines);
