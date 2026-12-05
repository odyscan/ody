namespace Odyssey.NuGet.Scanner;

/// <summary>A package found by a NuGet V3 search. <paramref name="Version"/> is the latest stable version.</summary>
public sealed record NuGetPackageSearchResult(
    string PackageId,
    string? Description,
    string? Version,
    long TotalDownloads,
    IReadOnlyList<string> Authors,
    string? IconUrl,
    string? ProjectUrl,
    IReadOnlyList<string> Tags);
