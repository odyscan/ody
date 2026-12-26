using System.Runtime.ExceptionServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NuGet.Versioning;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.NuGet.Scanner;

namespace Odyssey.NuGet.Discovery;

internal sealed partial class NuGetEnrichmentSourceDiscoverer
{
    /// <summary>One package's walk over its registration pages, newest version first.</summary>
    /// <remarks>
    /// A failed page or leaf is skipped so an older version can still answer. When none does, the first failure is
    /// thrown: the answer is unknown, not empty.
    /// </remarks>
    private sealed class RegistrationWalk(
        NuGetFeed feed,
        List<NuGetRegistrationPage> pages,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        private readonly Dictionary<int, IReadOnlyList<NuGetRegistrationLeaf>> _loadedPages = [];

        private int _catalogLeafFetches;
        private int _startWalkPageFetches;
        private Exception? _walkFailure;
        private VmrFallback? _vmr;
        private EnrichmentHint? _projectOnly;

        /// <summary>
        /// The first version naming a repository wins, with its source's start. Failing that, the newest VMR
        /// version, then the first naming only a projectUrl.
        /// </summary>
        public async Task<EnrichmentHint?> CollectLatestHintAsync()
        {
            await foreach (var summary in NewestThenStableFirst())
            {
                var capReachedWithHint =
                    _catalogLeafFetches >= MaxCatalogLeafFetches && (_projectOnly ?? _vmr?.Hint) is not null;
                if (capReachedWithHint)
                    break;
                if (Major(summary.Version) == _vmr?.Major)
                    continue;

                var full = await ReadLeafOrSkipAsync(summary);
                var hint = EnrichmentHint.From(
                    (full?.Repository?.Url, UrlKind.Repository),
                    (full?.ProjectUrl ?? summary.ProjectUrl, UrlKind.Project));

                if (hint is null)
                    continue;

                if (IsDotnetVmr(full?.Repository?.Url))
                {
                    _vmr = new VmrFallback(_vmr?.Hint ?? hint, Major(summary.Version));
                    continue;
                }

                if (hint.Candidates.Any(c => c.Kind == UrlKind.Repository))
                    return await WithStartAsync(hint, summary.Version);
                _projectOnly ??= hint;
            }

            return EndOfWalk();
        }

        private EnrichmentHint? EndOfWalk()
        {
            if (_walkFailure is not null)
                ExceptionDispatchInfo.Throw(_walkFailure);
            return _vmr?.Hint ?? _projectOnly;
        }

        private void Skip(Exception ex, string resource, string? url)
        {
            logger.LogDebug(ex, "Skipping NuGet {Resource} '{Url}' that failed to load", resource, url?.ToCredentialSafeUrl());
            _walkFailure ??= ex;
        }

        private async IAsyncEnumerable<NuGetCatalogEntry> NewestThenStableFirst()
        {
            var prereleases = new List<NuGetCatalogEntry>();
            var newest = true;
            var pageFetches = 0;

            for (var p = pages.Count - 1; p >= 0; p--)
            {
                if (!IsInlined(pages[p]) && ++pageFetches > MaxStableFirstPageFetches)
                {
                    foreach (var prerelease in prereleases)
                        yield return prerelease;
                    prereleases.Clear();
                }

                foreach (var summary in await PageNewestFirstOrEmptyAsync(p))
                {
                    if (newest || !VersionNormalizer.IsPrerelease(summary.Version))
                        yield return summary;
                    else
                        prereleases.Add(summary);
                    newest = false;
                }
            }

            foreach (var prerelease in prereleases)
                yield return prerelease;
        }

        private async Task<IEnumerable<NuGetCatalogEntry>> PageNewestFirstAsync(int page)
        {
            if (!_loadedPages.TryGetValue(page, out var leaves))
                _loadedPages[page] = leaves = await GetLeavesAsync(pages[page]);
            return leaves.Reverse().Select(l => l.CatalogEntry).OfType<NuGetCatalogEntry>();
        }

        private async Task<IEnumerable<NuGetCatalogEntry>> PageNewestFirstOrEmptyAsync(int page)
        {
            try
            {
                return await PageNewestFirstAsync(page);
            }
            catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
            {
                Skip(ex, "registration page", pages[page].Id);
                return [];
            }
        }

        private async Task<IReadOnlyList<NuGetRegistrationLeaf>> GetLeavesAsync(NuGetRegistrationPage page)
        {
            if (page.Items is { Count: > 0 } inlined)
                return inlined;

            if (string.IsNullOrWhiteSpace(page.Id))
                return [];

            var fetched = await feed.GetJsonAsync<NuGetRegistrationPage>(page.Id, cancellationToken);
            return fetched?.Items ?? [];
        }

        private bool MayReadLeaf(NuGetCatalogEntry summary) =>
            _catalogLeafFetches < MaxCatalogLeafFetches && !string.IsNullOrWhiteSpace(summary.Id);

        private Task<NuGetCatalogEntry?> ReadLeafAsync(NuGetCatalogEntry summary)
        {
            _catalogLeafFetches++;
            return feed.GetJsonAsync<NuGetCatalogEntry>(summary.Id!, cancellationToken);
        }

        private async Task<NuGetCatalogEntry?> ReadLeafOrSkipAsync(NuGetCatalogEntry summary)
        {
            if (!MayReadLeaf(summary))
                return null;

            try
            {
                return await ReadLeafAsync(summary);
            }
            catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
            {
                Skip(ex, "catalog leaf", summary.Id);
                return null;
            }
        }

        /// <summary>
        /// The hint with the start of its repository, and the start of the one before it, as far as the caps let the
        /// walk see. Only the move before that needs two versions in a row, since one alone can be a mistake.
        /// </summary>
        private async Task<EnrichmentHint> WithStartAsync(EnrichmentHint hint, string? sourceVersion)
        {
            var sourceRepos = hint.Candidates
                .Select(c => GitHubRepo.Parse(c.Url)?.FullName).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (sourceVersion is null || await FindMoveAsync(sourceVersion, sourceRepos, versionsNeeded: 1) is not { } move)
                return hint;

            var previous = await PreferRepositoryAsync(move, sourceRepos);
            var start = StartAt(move, previous.Url);
            if (start.PreviousRepositoryUrl.Length == 0)
                return hint.WithStart(start, sourceRepos);

            var previousRepos = new HashSet<string>([move.Previous.Name, previous.Name], StringComparer.OrdinalIgnoreCase);
            var earlier = await FindMoveAsync(move.PreviousVersion, previousRepos, versionsNeeded: 2);
            return hint.WithStart(
                start with { PreviousStart = earlier is null ? null : StartAt(earlier, earlier.Previous.Url) }, sourceRepos);
        }

        private static SourceStart StartAt(Move move, string previousUrl) =>
            new(move.FirstVersion, IsDotnetPlatformOnlyRepo(previousUrl) ? string.Empty : previousUrl);

        /// <summary>
        /// The newest move to <paramref name="repos"/> below <paramref name="newest"/>, or null when there is none or
        /// the caps hide it. <paramref name="versionsNeeded"/> in a row must name the previous repository.
        /// </summary>
        private async Task<Move?> FindMoveAsync(string newest, HashSet<string> repos, int versionsNeeded)
        {
            if (!NuGetVersion.TryParse(newest, out var source))
                return null;

            var newer = newest;
            Move? move = null;
            var versionsNaming = 0;
            await foreach (var (summary, version) in OlderVersionsNewestFirstAsync(source))
            {
                var named = GitHubRepository(summary.ProjectUrl);
                if (named is null && !MayReadLeaf(summary))
                    return null;

                named ??= await LeafRepositoryAsync(summary);
                if (named is { } other)
                {
                    if (repos.Contains(other.Name))
                        (move, versionsNaming) = (null, 0);
                    else if (other.Name.Equals(move?.Previous.Name, StringComparison.OrdinalIgnoreCase))
                        versionsNaming++;
                    else
                        (move, versionsNaming) = (new Move(newer, version, summary, other), 1);
                }

                if (versionsNaming == versionsNeeded)
                    return move;

                newer = version;
            }

            return null;
        }

        /// <summary>
        /// The repository the move's previous version names as its own. Its project site may be another one on GitHub,
        /// without the notes.
        /// </summary>
        private async Task<(string Url, string Name)> PreferRepositoryAsync(Move move, HashSet<string> sourceRepos)
        {
            var siteDecided = GitHubRepository(move.Summary.ProjectUrl) is not null;
            if (!siteDecided || IsDotnetPlatformOnlyRepo(move.Previous.Url) || !MayReadLeaf(move.Summary))
                return move.Previous;

            return await LeafRepositoryAsync(move.Summary) is { } repository && !sourceRepos.Contains(repository.Name)
                ? repository
                : move.Previous;
        }

        private async IAsyncEnumerable<(NuGetCatalogEntry Summary, string Version)> OlderVersionsNewestFirstAsync(
            NuGetVersion source)
        {
            for (var p = pages.Count - 1; p >= 0; p--)
            {
                if (!IsInlined(pages[p]) && !_loadedPages.ContainsKey(p) && ++_startWalkPageFetches > MaxStartWalkPageFetches)
                    yield break;

                foreach (var summary in await PageNewestFirstAsync(p))
                {
                    if (summary.Version is not { } versionString
                        || !NuGetVersion.TryParse(versionString, out var version) || version >= source)
                    {
                        continue;
                    }

                    yield return (summary, versionString);
                }
            }
        }

        private async Task<(string Url, string Name)?> LeafRepositoryAsync(NuGetCatalogEntry summary)
        {
            try
            {
                var full = await ReadLeafAsync(summary);
                return GitHubRepository(full?.Repository?.Url) ?? GitHubRepository(full?.ProjectUrl);
            }
            catch (JsonException ex)
            {
                logger.LogDebug(ex, "Catalog leaf '{Url}' names no readable repository", summary.Id?.ToCredentialSafeUrl());
                return null;
            }
        }
    }
}
