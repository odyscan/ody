using System.Collections.Concurrent;
using System.Globalization;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The migration guides for an update that crosses a major: one per major crossed, or, when none names one, the
/// guide that names no major. A known guide wins, then one the major's release notes link to. The rest come from the
/// repository of the package's GitHub Releases source, listed once for all its packages, each of which picks its own.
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

    /// <summary>One package at a time per repository, so the others find what the first one listed.</summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _turns = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The guides for <paramref name="entry"/>'s update through <paramref name="versions"/>, lowest first; offline,
    /// only a kept repository listing is used.
    /// </summary>
    public async Task<MigrationGuideAnswer> ForAsync(
        InventoryEntry entry, string fromVersion, IReadOnlyList<VersionDelta> versions, bool online, CancellationToken cancellationToken)
    {
        var crossed = CrossedMajors(fromVersion, versions[^1].VersionString);
        if (crossed.Count == 0)
        {
            return MigrationGuideAnswer.None;
        }

        var repository = await RepositoryOfAsync(entry, cancellationToken).ConfigureAwait(false);
        var known = repository is null ? [] : KnownMigrationGuides.Of(repository, entry.Identifier, crossed);
        List<MigrationGuide> guides = [.. known, .. LinkedMigrationGuides.Of(Missing(crossed, known), versions)];

        var couldNotLook = false;
        var missing = Missing(crossed, guides);
        if (missing.Count > 0 && repository is not null)
        {
            var listed = await ListedInTurnAsync(repository, entry.Identifier, missing, online, cancellationToken).ConfigureAwait(false);
            couldNotLook = listed.CouldNotLook;
            guides.AddRange(listed.Guides.Where(g => g.Major is not { } major || missing.Contains(major)));
        }

        return new MigrationGuideAnswer(Picked(guides), couldNotLook);
    }

    private static List<int> Missing(IReadOnlyList<int> majors, IReadOnlyList<MigrationGuide> guides) =>
        [.. majors.Where(major => guides.All(g => g.Major != major))];

    private async Task<MigrationGuideAnswer> ListedInTurnAsync(
        GitHubRepo repository, string package, IReadOnlyList<int> majors, bool online, CancellationToken cancellationToken)
    {
        var turn = _turns.GetOrAdd(repository.FullName, _ => new SemaphoreSlim(1, 1));
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ListedAsync(repository, package, majors, online, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>The guides in the repository for <paramref name="package"/>, listed again when the kept ones miss a major.</summary>
    private async Task<MigrationGuideAnswer> ListedAsync(
        GitHubRepo repository, string package, IReadOnlyList<int> majors, bool online, CancellationToken cancellationToken)
    {
        var kept = await store.GetAsync(repository, cancellationToken).ConfigureAwait(false);
        var keptGuides = kept?.Listing.For(package) ?? [];
        var now = time.GetUtcNow().UtcDateTime;
        if (kept is { ListedAt: var listedAt } && (Missing(majors, keptGuides).Count == 0 || now - listedAt < ListAgainAfter))
        {
            return new MigrationGuideAnswer(keptGuides, CouldNotLook: false);
        }

        var unanswered = new MigrationGuideAnswer(keptGuides, CouldNotLook: true);
        if (!online || (_failedAt.TryGetValue(repository.FullName, out var failedAt) && now - failedAt < RetryFailedAfter))
        {
            return unanswered;
        }

        var found = await finder.FindAsync(repository, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            _failedAt[repository.FullName] = now;
            return unanswered;
        }

        await store.SaveAsync(repository, found, now, cancellationToken).ConfigureAwait(false);
        return new MigrationGuideAnswer(found.For(package), CouldNotLook: false);
    }

    private async Task<GitHubRepo?> RepositoryOfAsync(InventoryEntry entry, CancellationToken cancellationToken) =>
        (await localStore.ListEnrichmentSourcesAsync(entry.Id, cancellationToken).ConfigureAwait(false))
            .Where(source => source.Type == ScanSourceType.GitHubReleases)
            .Select(source => GitHubRepo.Parse(source.Url))
            .FirstOrDefault(repository => repository is not null
                && !repository.FullName.Equals(DotnetReleaseNotesRepository, StringComparison.OrdinalIgnoreCase));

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
