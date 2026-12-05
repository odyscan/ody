namespace Odyssey.NuGet.Scanner;

/// <summary>
/// A package's metadata from the Registration resource, read from its newest listed version, stable first. The
/// resource has no repository field, so <paramref name="RepositoryUrl"/> is <paramref name="ProjectUrl"/> when that
/// is on GitHub, else null.
/// </summary>
public sealed record NuGetPackageDetailsResult(
    string PackageId,
    string? Description,
    string? Version,
    IReadOnlyList<string> Authors,
    string? IconUrl,
    string? ProjectUrl,
    string? RepositoryUrl,
    string? RepositoryType,
    string? LicenseExpression,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> TargetFrameworks);
