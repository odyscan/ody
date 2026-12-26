using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.KnownSources;
using Odyssey.Orchestration.Discovery.Services;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Finds and saves the enrichment sources (GitHub Releases, changelog, RSS) of the integrations that have none
/// yet, several at once, before <c>scan</c> polls. A failed lookup is retried on the next scan; one that found
/// nothing waits a week, or until <c>discover</c> sees a new version. A package whose saved sources are not those
/// of the repository listed for it is looked up again, so an entry added in a new ody reaches workspaces that exist already.
/// </summary>
internal sealed class EnrichmentSourceBackfill(
    ILogger<EnrichmentSourceBackfill> logger,
    ILocalStore store,
    IServiceScopeFactory scopeFactory)
{
    private const int LookupsAtOnce = 8;

    private static readonly TimeSpan NothingFoundWait = TimeSpan.FromDays(7);

    /// <summary>
    /// Saves the sources found with <paramref name="stamp"/> as their discovered-at time, and writes a progress
    /// line to <paramref name="context"/> as each lookup ends.
    /// </summary>
    public async Task RunAsync(
        IReadOnlyList<InventoryEntry> candidates,
        DateTime stamp,
        Func<InventoryEntry, CancellationToken, Task<AuthCredential>> credentialFor,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        List<InventoryEntry> pending = [];
        foreach (var entry in candidates.Where(CanBeLookedUp))
        {
            if (IsStale(entry, stamp) || await MissesListedRepositoryAsync(entry, cancellationToken).ConfigureAwait(false))
            {
                pending.Add(entry);
            }
        }

        if (pending.Count == 0)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<EnrichmentSourceResolver>();
        using var oneSaveAtATime = new SemaphoreSlim(1, 1);
        var progress = new Lock();
        var ended = 0;
        var failed = 0;
        var limitedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await Parallel.ForEachAsync(
            pending,
            new ParallelOptions { MaxDegreeOfParallelism = LookupsAtOnce, CancellationToken = cancellationToken },
            async (entry, ct) =>
            {
                var (sources, rateLimitedBy) = await LookUpAsync(resolver, entry, credentialFor, ct).ConfigureAwait(false);
                if (sources is not null)
                {
                    await SaveAsync(entry, sources, stamp, oneSaveAtATime, ct).ConfigureAwait(false);
                }

                lock (progress)
                {
                    failed += sources is null && rateLimitedBy.Count == 0 ? 1 : 0;
                    limitedHosts.UnionWith(rateLimitedBy);
                    ScanProgressLines.FindingSources(context, ++ended, pending.Count);
                }
            }).ConfigureAwait(false);

        if (failed > 0)
        {
            logger.LogWarning(
                "Could not look up changelog sources for {Failed} package(s); the next scan tries again.", failed);
            ScanProgressLines.SourceLookupsFailed(context, failed);
        }

        foreach (var host in limitedHosts.Order(StringComparer.Ordinal))
        {
            ScanProgressLines.SourceLookupsRateLimited(context, host);
        }
    }

    /// <summary>
    /// The sources found, or <c>null</c> when the lookup failed; then <c>RateLimitedBy</c> names the hosts that
    /// held it back, if a rate limit did.
    /// </summary>
    private async Task<(IReadOnlyList<DiscoveredEnrichmentSource>? Sources, IReadOnlyList<string> RateLimitedBy)> LookUpAsync(
        EnrichmentSourceResolver resolver,
        InventoryEntry entry,
        Func<InventoryEntry, CancellationToken, Task<AuthCredential>> credentialFor,
        CancellationToken cancellationToken)
    {
        try
        {
            var credential = await credentialFor(entry, cancellationToken).ConfigureAwait(false);
            var sources = await resolver
                .ResolveAsync(entry.Ecosystem, entry.Identifier, entry.ResolvedFeedUrl, credential, cancellationToken)
                .ConfigureAwait(false);
            if (sources.Count == 0)
            {
                logger.LogDebug(
                    "Found no enrichment sources for {Ecosystem}/{Name}; scans look again in a week, or at a new version.",
                    entry.Ecosystem,
                    entry.Identifier);
            }

            return (sources, []);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            var rateLimitedBy = RateLimitedBy(ex);
            if (rateLimitedBy.Count > 0)
            {
                logger.LogDebug(
                    "Rate limits held back the enrichment source lookup for {Ecosystem}/{Name}; the next scan tries again.",
                    entry.Ecosystem,
                    entry.Identifier);
                return (null, rateLimitedBy);
            }

            logger.LogInformation(
                ex,
                "Failed to look up enrichment sources for {Ecosystem}/{Name}; the next scan tries again.",
                entry.Ecosystem,
                entry.Identifier);
            return (null, []);
        }
    }

    /// <summary>One save at a time, as SQLite takes one writer. A failed save leaves the stamp empty.</summary>
    private async Task SaveAsync(
        InventoryEntry entry,
        IReadOnlyList<DiscoveredEnrichmentSource> sources,
        DateTime stamp,
        SemaphoreSlim oneSaveAtATime,
        CancellationToken cancellationToken)
    {
        await oneSaveAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await (sources.Count == 0
                    ? store.MarkNoEnrichmentSourcesFoundAsync(entry.Id, stamp, cancellationToken)
                    : store.SaveEnrichmentSourcesAsync(entry.Id, sources, stamp, cancellationToken))
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogWarning(
                ex,
                "Could not save the enrichment sources found for {Ecosystem}/{Name}; the next scan looks again.",
                entry.Ecosystem,
                entry.Identifier);
        }
        finally
        {
            oneSaveAtATime.Release();
        }
    }

    private static List<string> RateLimitedBy(Exception? failure) => failure switch
    {
        HostRateLimitedException limited => [limited.Host],
        AggregateException several => [.. several.InnerExceptions.SelectMany(RateLimitedBy)],
        null => [],
        _ => RateLimitedBy(failure.InnerException),
    };

    private static bool CanBeLookedUp(InventoryEntry entry) =>
        HasEnrichmentDiscoverer(entry.Ecosystem) && !string.IsNullOrEmpty(entry.ResolvedFeedUrl);

    private async Task<bool> MissesListedRepositoryAsync(InventoryEntry entry, CancellationToken cancellationToken) =>
        KnownRepositories.Of(entry.Ecosystem, entry.Identifier) is { } listed
        && KnownRepositories.IsMissingFrom(
            await store.ListEnrichmentSourcesAsync(entry.Id, cancellationToken).ConfigureAwait(false), listed);

    private static bool IsStale(InventoryEntry entry, DateTime now) =>
        entry.EnrichmentSourcesDiscoveredAt is not { } lookedUp
        || (!entry.HasEnrichmentSources && now - lookedUp >= NothingFoundWait);

    private static bool HasEnrichmentDiscoverer(string ecosystem) =>
        ecosystem.IsEcosystem(NuGetEcosystem.Key) || ecosystem.IsEcosystem(NpmEcosystem.Key);
}
