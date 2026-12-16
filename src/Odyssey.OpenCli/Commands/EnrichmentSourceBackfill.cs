using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// Finds and saves the enrichment sources (GitHub Releases, changelog, RSS) of integrations that have none yet,
/// before <c>scan</c> polls. Looks up several at once, with no limit on the whole pass: each request has its own
/// timeout. A failure on one integration is logged and skipped, and it is retried on the next run.
/// </summary>
internal sealed class EnrichmentSourceBackfill(
    ILogger<EnrichmentSourceBackfill> logger,
    ILocalStore store,
    IServiceScopeFactory scopeFactory)
{
    private const int LookupsAtOnce = 8;

    /// <summary>
    /// Resolves sources for each candidate that needs them, and saves those that found any, recording
    /// <paramref name="stamp"/> as their discovered-at time. <paramref name="credentialFor"/> gives an entry's feed
    /// credential. Writes a progress line to <paramref name="error"/> as each lookup ends.
    /// </summary>
    public async Task RunAsync(
        IReadOnlyList<InventoryEntry> candidates,
        DateTime stamp,
        Func<InventoryEntry, CancellationToken, Task<AuthCredential>> credentialFor,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var pending = candidates.Where(NeedsResolution).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var run = new BackfillRun(scope.ServiceProvider.GetRequiredService<EnrichmentSourceResolver>(), stamp, credentialFor);
        var progress = new Lock();
        var ended = 0;
        var failed = 0;

        await Parallel.ForEachAsync(
            pending,
            new ParallelOptions { MaxDegreeOfParallelism = LookupsAtOnce, CancellationToken = cancellationToken },
            async (entry, ct) =>
            {
                var found = await FindAndSaveAsync(run, entry, ct).ConfigureAwait(false);
                lock (progress)
                {
                    failed += found ? 0 : 1;
                    ScanProgressLines.FindingSources(error, ++ended, pending.Count);
                }
            }).ConfigureAwait(false);

        if (failed > 0)
        {
            logger.LogWarning(
                "Could not look up changelog sources for {Failed} packages; the next scan tries again.", failed);
            ScanProgressLines.SourceLookupsFailed(error, failed);
        }
    }

    /// <summary>Whether the lookup and the save went through, whatever they found.</summary>
    private async Task<bool> FindAndSaveAsync(BackfillRun run, InventoryEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            var credential = await run.CredentialFor(entry, cancellationToken).ConfigureAwait(false);
            var sources = await run.Resolver
                .ResolveAsync(entry.Ecosystem, entry.Identifier, entry.ResolvedFeedUrl, credential, cancellationToken)
                .ConfigureAwait(false);
            if (sources.Count == 0)
            {
                logger.LogDebug(
                    "Found no enrichment sources for {Ecosystem}/{Name}; the next run tries again.",
                    entry.Ecosystem,
                    entry.Identifier);
                return true;
            }

            await run.Saves.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await store.SaveEnrichmentSourcesAsync(entry.Id, sources, run.Stamp, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                run.Saves.Release();
            }

            return true;
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogInformation(
                ex,
                "Failed to find enrichment sources for {Ecosystem}/{Name}; the next run tries again.",
                entry.Ecosystem,
                entry.Identifier);
            return false;
        }
    }

    /// <summary>What every lookup of one pass shares. Saves go one at a time, as SQLite takes one writer.</summary>
    private sealed record BackfillRun(
        EnrichmentSourceResolver Resolver,
        DateTime Stamp,
        Func<InventoryEntry, CancellationToken, Task<AuthCredential>> CredentialFor)
    {
        public SemaphoreSlim Saves { get; } = new(1, 1);
    }

    private static bool NeedsResolution(InventoryEntry entry) =>
        entry.EnrichmentSourcesDiscoveredAt is null
        && HasEnrichmentDiscoverer(entry.Ecosystem)
        && !string.IsNullOrEmpty(entry.ResolvedFeedUrl);

    private static bool HasEnrichmentDiscoverer(string ecosystem) =>
        ecosystem.IsEcosystem(NuGetEcosystem.Key) || ecosystem.IsEcosystem(NpmEcosystem.Key);
}
