using System.Collections.Concurrent;
using System.Globalization;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The migration guides for an update that crosses a major: one per major crossed, or, when none names one, the
/// guide that names no major. Guides come from the repository of the package's GitHub Releases source, and are kept
/// per repository, so packages that share it share one listing.
/// </summary>
internal sealed class MigrationGuideLookup(
    ILocalStore localStore, MigrationGuideStore store, MigrationGuideFinder finder, TimeProvider time)
{
    private static readonly TimeSpan ListAgainAfter = TimeSpan.FromDays(1);

    /// <summary>How long a repository whose lookup failed is left alone, so its other packages don't repeat it.</summary>
    private static readonly TimeSpan RetryFailedAfter = TimeSpan.FromMinutes(10);

    /// <summary>A version above this major is a date or a build number, not a major.</summary>
    private const int MaxMajor = 999;

    private readonly ConcurrentDictionary<string, DateTime> _failedAt = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The guides for <paramref name="entry"/>'s update; offline, only the kept ones.</summary>
    public async Task<IReadOnlyList<MigrationGuide>> ForAsync(
        InventoryEntry entry, string fromVersion, string toVersion, bool online, CancellationToken cancellationToken)
    {
        var crossed = CrossedMajors(fromVersion, toVersion);
        if (crossed.Count == 0 || await RepositoryOfAsync(entry, cancellationToken).ConfigureAwait(false) is not { } repository)
        {
            return [];
        }

        var kept = await store.GetAsync(repository, cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow().UtcDateTime;
        var guides = kept?.Guides ?? [];
        if (online
            && (kept is null || (!NamesEvery(guides, crossed) && now - kept.Value.ListedAt >= ListAgainAfter))
            && !(_failedAt.TryGetValue(repository.FullName, out var failedAt) && now - failedAt < RetryFailedAfter))
        {
            var found = await finder.FindAsync(repository, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                _failedAt[repository.FullName] = now;
            }
            else
            {
                await store.SaveAsync(repository, found, now, cancellationToken).ConfigureAwait(false);
                guides = found;
            }
        }

        return Picked(guides, crossed);
    }

    private async Task<GitHubRepo?> RepositoryOfAsync(InventoryEntry entry, CancellationToken cancellationToken) =>
        (await localStore.ListEnrichmentSourcesAsync(entry.Id, cancellationToken).ConfigureAwait(false))
            .Where(source => source.Type == ScanSourceType.GitHubReleases)
            .Select(source => GitHubRepo.Parse(source.Url))
            .FirstOrDefault(repository => repository is not null);

    private static bool NamesEvery(IReadOnlyList<MigrationGuide> guides, IReadOnlyList<int> majors) =>
        majors.All(major => guides.Any(g => g.Major == major));

    private static IReadOnlyList<MigrationGuide> Picked(IReadOnlyList<MigrationGuide> guides, IReadOnlyList<int> crossed)
    {
        List<MigrationGuide> named = [.. guides.Where(g => g.Major is { } major && crossed.Contains(major)).OrderBy(g => g.Major)];
        return named.Count > 0 ? named : [.. guides.Where(g => g.Major is null)];
    }

    /// <summary>The majors above <paramref name="from"/>'s, up to <paramref name="to"/>'s; empty when either is unreadable.</summary>
    private static IReadOnlyList<int> CrossedMajors(string from, string to) =>
        MajorOf(from) is { } fromMajor && MajorOf(to) is { } toMajor && toMajor > fromMajor
            ? [.. Enumerable.Range(fromMajor + 1, toMajor - fromMajor)]
            : [];

    private static int? MajorOf(string version) =>
        int.TryParse(version.TrimStart('v', 'V').Split('.', '-', '+')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
        && major <= MaxMajor
            ? major
            : null;
}
