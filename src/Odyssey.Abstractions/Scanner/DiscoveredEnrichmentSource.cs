namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// An enrichment source found by probing package metadata URLs. <paramref name="Type"/> is
/// <see cref="ScanSourceType.GitHubReleases"/>, <see cref="ScanSourceType.Changelog"/> or
/// <see cref="ScanSourceType.Rss"/>; <paramref name="Description"/> is empty when there is none;
/// <paramref name="IsVerified"/> says whether a request confirmed the URL is reachable.
/// </summary>
public sealed record DiscoveredEnrichmentSource(
    ScanSourceType Type,
    string Url,
    string Name,
    string Description,
    bool IsVerified)
{
    /// <summary>The oldest version the source applies to, or <see langword="null"/> for every version.</summary>
    public string? FirstVersion { get; init; }

    /// <summary>
    /// The version from which another repository applies instead, or <see langword="null"/> when the source still does.
    /// </summary>
    public string? EndVersion { get; init; }
}
