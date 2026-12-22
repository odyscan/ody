using System.Collections.Concurrent;
using System.Globalization;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The migration guides for an update that crosses a major: one per major crossed, or, when none names one, the
/// guide that names no major. A known guide wins; the rest come from the repository of the package's GitHub Releases
/// source, and are kept per repository, so packages that share it share one listing.
/// </summary>
internal sealed class MigrationGuideLookup(
    ILocalStore localStore, MigrationGuideStore store, MigrationGuideFinder finder, TimeProvider time)
{
    private static readonly TimeSpan ListAgainAfter = TimeSpan.FromDays(1);

    /// <summary>How long a repository is left alone after a failed lookup, so its packages don't repeat it.</summary>
    private static readonly TimeSpan RetryFailedAfter = TimeSpan.FromMinutes(10);

    /// <summary>A version above this major is a date or a build number, not a major.</summary>
    private const int MaxMajor = 999;

    /// <summary>.NET's release notes: no package is built there, so it has no package's guides.</summary>
    private const string DotnetReleaseNotesRepository = "dotnet/core";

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

        var known = KnownMigrationGuides.Of(repository, crossed);
        List<int> missing = [.. crossed.Where(major => known.All(g => g.Major != major))];
        if (missing.Count == 0)
        {
            return known;
        }

        var listed = await ListedAsync(repository, missing, online, cancellationToken).ConfigureAwait(false);
        return Picked([.. known, .. listed.Where(g => g.Major is not { } major || missing.Contains(major))]);
    }

    /// <summary>The guides in the repository, listed again when the kept ones miss a major.</summary>
    private async Task<IReadOnlyList<MigrationGuide>> ListedAsync(
        GitHubRepo repository, IReadOnlyList<int> majors, bool online, CancellationToken cancellationToken)
    {
        var kept = await store.GetAsync(repository, cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow().UtcDateTime;
        var guides = kept?.Guides ?? [];
        if (online
            && (kept is null || (!NamesEvery(guides, majors) && now - kept.Value.ListedAt >= ListAgainAfter))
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

        return guides;
    }

    private async Task<GitHubRepo?> RepositoryOfAsync(InventoryEntry entry, CancellationToken cancellationToken) =>
        (await localStore.ListEnrichmentSourcesAsync(entry.Id, cancellationToken).ConfigureAwait(false))
            .Where(source => source.Type == ScanSourceType.GitHubReleases)
            .Select(source => GitHubRepo.Parse(source.Url))
            .FirstOrDefault(repository => repository is not null
                && !repository.FullName.Equals(DotnetReleaseNotesRepository, StringComparison.OrdinalIgnoreCase));

    private static bool NamesEvery(IReadOnlyList<MigrationGuide> guides, IReadOnlyList<int> majors) =>
        majors.All(major => guides.Any(g => g.Major == major));

    private static IReadOnlyList<MigrationGuide> Picked(IReadOnlyList<MigrationGuide> guides)
    {
        List<MigrationGuide> named = [.. guides.Where(g => g.Major is not null).OrderBy(g => g.Major)];
        return named.Count > 0 ? named : guides;
    }

    /// <summary>The majors above the first version's, up to the second's; empty when either is unreadable.</summary>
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
