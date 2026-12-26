using System.Collections.Concurrent;
using Odyssey.Abstractions;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The migration guides for an update that crosses a major. The repository of the package's GitHub Releases source is
/// listed once for all its packages, each of which picks its own.
/// </summary>
internal sealed class MigrationGuideLookup(
    ILocalStore localStore,
    MigrationGuideStore store,
    MigrationGuideFinder finder,
    AmbientGitHubTokenReader gitHubToken,
    TimeProvider time)
{
    /// <summary>How long a repository is left alone after a failed lookup, so its packages don't repeat it.</summary>
    private static readonly TimeSpan RetryFailedAfter = TimeSpan.FromMinutes(10);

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
        if (!MigrationGuideSearch.CrossesAMajor(fromVersion, versions[^1].VersionString))
        {
            return MigrationGuideAnswer.None;
        }

        var sources = await localStore.ListEnrichmentSourcesAsync(entry.Id, cancellationToken).ConfigureAwait(false);
        var repository = MigrationGuideSearch.RepositoryOf(
            sources.Where(source => source.EndVersion is null).Select(source => (source.Type, source.Url)));
        var search = MigrationGuideSearch.For(entry.Identifier, repository, fromVersion, versions);
        return search.NeedsRepository
            ? await ListedInTurnAsync(search, search.Repository, online, cancellationToken).ConfigureAwait(false)
            : search.Answer(kept: null, couldNotLook: false);
    }

    private async Task<MigrationGuideAnswer> ListedInTurnAsync(
        MigrationGuideSearch search, GitHubRepo repository, bool online, CancellationToken cancellationToken)
    {
        var turn = _turns.GetOrAdd(repository.FullName, _ => new SemaphoreSlim(1, 1));
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow().UtcDateTime;
            var kept = await store.GetAsync(repository, cancellationToken).ConfigureAwait(false);
            if (online && !search.IsAnsweredBy(kept, now))
            {
                kept = await ListAsync(repository, now, cancellationToken).ConfigureAwait(false) ?? kept;
            }

            return search.Answer(kept, couldNotLook: !search.IsAnsweredBy(kept, now));
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>What the repository holds now, or null when it gave no answer, now or a short while ago.</summary>
    private async Task<KeptMigrationGuides?> ListAsync(GitHubRepo repository, DateTime now, CancellationToken cancellationToken)
    {
        if (_failedAt.TryGetValue(repository.FullName, out var failedAt) && now - failedAt < RetryFailedAfter)
        {
            return null;
        }

        var credential = await gitHubToken.GetCredentialAsync().ConfigureAwait(false);
        var found = await finder.FindAsync(repository, credential, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            _failedAt[repository.FullName] = now;
            return null;
        }

        var listed = new KeptMigrationGuides(now, found);
        await store.SaveAsync(repository, listed, cancellationToken).ConfigureAwait(false);
        return listed;
    }
}
