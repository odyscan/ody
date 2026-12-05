namespace Odyssey.Npm.Scanner;

/// <summary>
/// A package from an npm registry search. <paramref name="Scope"/> is the scope without its <c>@</c>
/// (<c>angular</c> for <c>@angular/core</c>), or null; <paramref name="Version"/> is the latest version.
/// </summary>
public sealed record NpmPackageSearchResult(
    string PackageId,
    string? Scope,
    string? Description,
    string? Version,
    IReadOnlyList<string> Keywords,
    string? Author,
    string? NpmUrl,
    string? HomepageUrl,
    string? RepositoryUrl);
