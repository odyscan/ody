using System.Text.Json;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Discovery.KnownSources;

/// <summary>
/// The GitHub repositories of <c>known-sources.json</c>, for packages whose own metadata leads to none or to the
/// wrong one. <c>CONTRIBUTING.md</c> says how to add one.
/// </summary>
public static class KnownRepositories
{
    private const string ListResource = "known-sources.json";

    /// <summary>Each repository, by ecosystem and package id.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, GitHubRepo>> All { get; } = Parse(ReadList());

    /// <summary>The package's listed repository, or null when the list leaves it out.</summary>
    public static GitHubRepo? Of(string ecosystem, string package) =>
        All.GetValueOrDefault(ecosystem)?.GetValueOrDefault(package);

    /// <summary>
    /// Whether <paramref name="saved"/> differs from what <paramref name="listed"/> gives: its releases for every version,
    /// and no other repository. A list that names a repository by its old name keeps this true, so the package is looked
    /// up in every scan.
    /// </summary>
    public static bool IsMissingFrom(IReadOnlyList<DiscoveredEnrichmentSource> saved, GitHubRepo listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        return !saved.Any(source => source is { Type: ScanSourceType.GitHubReleases, FirstVersion: null } && IsIn(listed, source) is true)
            || saved.Any(source => IsIn(listed, source) is false);
    }

    /// <summary>Null when the source is not on GitHub.</summary>
    private static bool? IsIn(GitHubRepo repository, DiscoveredEnrichmentSource source) =>
        GitHubRepo.Parse(source.Url)?.FullName.Equals(repository.FullName, StringComparison.OrdinalIgnoreCase);

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, GitHubRepo>> Parse(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(json, JsonSerializerOptions.Strict)!
            .ToDictionary(ecosystem => ecosystem.Key, ecosystem => ByPackage(ecosystem.Value), StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, GitHubRepo> ByPackage(Dictionary<string, string?> entries)
    {
        var repositories = new Dictionary<string, GitHubRepo>(StringComparer.OrdinalIgnoreCase);
        foreach (var (package, repository) in entries)
        {
            if (!repositories.TryAdd(package, RepositoryOf(package, repository)))
                throw new FormatException($"{ListResource}: {package} is listed twice; upper and lower case are the same package.");
        }

        return repositories;
    }

    /// <summary>Takes only <c>owner/repo</c>, so every entry is written the same way.</summary>
    private static GitHubRepo RepositoryOf(string package, string? repository) =>
        GitHubRepo.Parse(repository ?? string.Empty) is { } parsed && parsed.FullName == repository
            ? parsed
            : throw new FormatException($"{ListResource}: {package} names \"{repository}\", not a repository such as \"owner/repo\".");

    private static string ReadList()
    {
        using var stream = typeof(KnownRepositories).Assembly.GetManifestResourceStream(ListResource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
