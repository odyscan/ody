using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// Resolves a scanned feed's credential from the developer's <c>nuget.config</c> / <c>.npmrc</c>, so a private
/// feed is polled with it instead of anonymously. Tokens are never stored: they are read on a feed's first scan and
/// cached for the run. A feed with no matching config resolves to <see cref="AuthCredential.None"/>.
/// </summary>
internal sealed class FeedCredentialResolver(
    OdysseyWorkspace workspace,
    IEnumerable<IFeedCredentialReader> readers,
    ILogger<FeedCredentialResolver> logger)
{
    private readonly IReadOnlyDictionary<string, IFeedCredentialReader> _readers =
        readers.ByEcosystem();

    private readonly ConcurrentDictionary<(string Ecosystem, string FeedUrl), Lazy<AuthCredential>> _cache = new();

    private readonly ConcurrentDictionary<(string Ecosystem, string FeedUrl), CredentialDenial> _denials = new();

    private readonly ConcurrentDictionary<(string Ecosystem, string FeedUrl), bool> _failedFeeds = new();

    /// <summary>
    /// Every feed this run withheld a credential from. The scan lists them at the end with the integrations
    /// on each feed, which the gate's own log warning cannot do.
    /// </summary>
    public IReadOnlyCollection<DeniedFeed> Denials =>
        [.. _denials.Select(entry => new DeniedFeed(entry.Key.Ecosystem, entry.Key.FeedUrl, entry.Value))];

    private readonly RepositoryTrustRoot _trustRoot = RepositoryTrustRoot.Resolve(workspace.RepositoryRoot);

    /// <summary>
    /// Resolves the credential for <paramref name="feedUrl"/> from the configs reachable from each of
    /// <paramref name="manifestDirectories"/> (absolute or repo-relative), or from the repository root when
    /// none are given. The nearest config wins. A feed already resolved this run returns that credential,
    /// whatever directories are passed.
    /// </summary>
    public AuthCredential Resolve(string ecosystem, string feedUrl, IReadOnlyList<string>? manifestDirectories = null) =>
        _cache.GetOrAdd(
            (ecosystem, feedUrl),
            key => new Lazy<AuthCredential>(
                () => ResolveUncached(key.Ecosystem, key.FeedUrl, manifestDirectories))).Value;

    /// <summary>
    /// Resolves each feed of <paramref name="entries"/> once, from the directories of every integration on it,
    /// so the credential this run keeps for a feed does not depend on which integration asks first. A feed that
    /// fails is kept out of the cache: each of its integrations then searches its own directories.
    /// </summary>
    public async Task ResolveFeedsAsync(
        IEnumerable<InventoryEntry> entries,
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences,
        CancellationToken ct)
    {
        var feeds = entries
            .Where(e => !string.IsNullOrEmpty(e.ResolvedFeedUrl))
            .GroupBy(e => (e.Ecosystem, FeedUrl: e.ResolvedFeedUrl));
        foreach (var feed in feeds.Where(f => !_cache.ContainsKey(f.Key)))
        {
            try
            {
                await ResolveFeedAsync(feed, listOccurrences, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex.IsFailureNotCancellation(ct))
            {
                logger.LogInformation(
                    ex,
                    "Could not resolve the {Ecosystem} feed {FeedUrl} for all its packages; each resolves it alone.",
                    feed.Key.Ecosystem,
                    feed.Key.FeedUrl.ToCredentialSafeUrl());
                ResolveAloneFromNowOn(feed.Key);
            }
        }
    }

    private async Task ResolveFeedAsync(
        IGrouping<(string Ecosystem, string FeedUrl), InventoryEntry> feed,
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences,
        CancellationToken ct)
    {
        var manifestDirectories = new List<string>();
        foreach (var entry in feed)
        {
            var occurrences = await listOccurrences(entry.Id, ct).ConfigureAwait(false);
            manifestDirectories.AddRange(occurrences.Select(o => NormalizeManifestDirectory(o.ManifestPath)));
        }

        var distinct = manifestDirectories.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Resolve(feed.Key.Ecosystem, feed.Key.FeedUrl, distinct);
    }

    /// <summary>A <see cref="Lazy{T}"/> keeps the exception it threw, so a failed feed must leave the cache.</summary>
    private void ResolveAloneFromNowOn((string Ecosystem, string FeedUrl) feed)
    {
        _cache.TryRemove(feed, out _);
        _failedFeeds[feed] = true;
    }

    /// <summary>
    /// The credential for <paramref name="entry"/>'s stored feed, searched from every directory the
    /// integration was found in, so a credential in a nested config is found too.
    /// </summary>
    public async Task<AuthCredential> ResolveForAsync(
        InventoryEntry entry,
        Func<Guid, CancellationToken, Task<IReadOnlyList<OccurrenceRecord>>> listOccurrences,
        CancellationToken ct)
    {
        var feed = (entry.Ecosystem, entry.ResolvedFeedUrl);
        if (_cache.TryGetValue(feed, out var resolved))
        {
            return resolved.Value;
        }

        var occurrences = await listOccurrences(entry.Id, ct).ConfigureAwait(false);
        var manifestDirectories = occurrences
            .Select(o => NormalizeManifestDirectory(o.ManifestPath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return _failedFeeds.ContainsKey(feed)
            ? ResolveUncached(entry.Ecosystem, entry.ResolvedFeedUrl, manifestDirectories)
            : Resolve(entry.Ecosystem, entry.ResolvedFeedUrl, manifestDirectories);
    }

    private AuthCredential ResolveUncached(string ecosystem, string feedUrl, IReadOnlyList<string>? manifestDirectories)
    {
        if (!_readers.TryGetValue(ecosystem, out var reader))
        {
            return AuthCredential.None;
        }

        foreach (var root in SearchRoots(manifestDirectories))
        {
            var resolution = reader.Resolve(root, feedUrl, _trustRoot);

            if (resolution.Denial is { } denial)
            {
                _denials[(ecosystem, feedUrl)] = denial;
                return AuthCredential.None;
            }

            if (!resolution.Credential.IsAnonymous)
            {
                return resolution.Credential;
            }
        }

        return AuthCredential.None;
    }

    private IEnumerable<string> SearchRoots(IReadOnlyList<string>? manifestDirectories)
    {
        var repoRoot = workspace.RepositoryRoot;
        if (manifestDirectories is not { Count: > 0 })
        {
            yield return repoRoot;
            yield break;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in manifestDirectories)
        {
            var root = string.IsNullOrEmpty(directory)
                ? repoRoot
                : Path.GetFullPath(Path.Combine(repoRoot, directory));
            if (seen.Add(root))
            {
                yield return root;
            }
        }
    }

    private static string NormalizeManifestDirectory(string manifestPath)
    {
        var directory = Path.GetDirectoryName(manifestPath);
        return string.IsNullOrEmpty(directory) ? string.Empty : directory.Replace('\\', '/');
    }
}
