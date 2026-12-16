using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Finds and saves the enrichment sources (GitHub Releases, changelog, RSS) of the integrations that have none
/// yet, several at once, before <c>scan</c> polls. A failed lookup is retried on the next scan.
/// </summary>
internal sealed class EnrichmentSourceBackfill(
    ILogger<EnrichmentSourceBackfill> logger,
    ILocalStore store,
    IServiceScopeFactory scopeFactory)
{
    private const int LookupsAtOnce = 8;

    /// <summary>
    /// Saves the sources found with <paramref name="stamp"/> as their discovered-at time, and writes a progress
    /// line to <paramref name="error"/> as each lookup ends.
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
        var resolver = scope.ServiceProvider.GetRequiredService<EnrichmentSourceResolver>();
        using var oneSaveAtATime = new SemaphoreSlim(1, 1);
        var progress = new Lock();
        var ended = 0;
        var failed = 0;

        await Parallel.ForEachAsync(
            pending,
            new ParallelOptions { MaxDegreeOfParallelism = LookupsAtOnce, CancellationToken = cancellationToken },
            async (entry, ct) =>
            {
                var sources = await LookUpAsync(resolver, entry, credentialFor, ct).ConfigureAwait(false);
                if (sources is { Count: > 0 })
                {
                    await SaveAsync(entry, sources, stamp, oneSaveAtATime, ct).ConfigureAwait(false);
                }

                lock (progress)
                {
                    failed += sources is null ? 1 : 0;
                    ScanProgressLines.FindingSources(error, ++ended, pending.Count);
                }
            }).ConfigureAwait(false);

        if (failed > 0)
        {
            logger.LogWarning(
                "Could not look up changelog sources for {Failed} package(s); the next scan tries again.", failed);
            ScanProgressLines.SourceLookupsFailed(error, failed);
        }
    }

    /// <summary>The sources found, or <c>null</c> when the lookup failed.</summary>
    private async Task<IReadOnlyList<DiscoveredEnrichmentSource>?> LookUpAsync(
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
                    "Found no enrichment sources for {Ecosystem}/{Name}; the next scan tries again.",
                    entry.Ecosystem,
                    entry.Identifier);
            }

            return sources;
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogInformation(
                ex,
                "Failed to look up enrichment sources for {Ecosystem}/{Name}; the next scan tries again.",
                entry.Ecosystem,
                entry.Identifier);
            return null;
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
            await store.SaveEnrichmentSourcesAsync(entry.Id, sources, stamp, cancellationToken).ConfigureAwait(false);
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

    private static bool NeedsResolution(InventoryEntry entry) =>
        entry.EnrichmentSourcesDiscoveredAt is null
        && HasEnrichmentDiscoverer(entry.Ecosystem)
        && !string.IsNullOrEmpty(entry.ResolvedFeedUrl);

    private static bool HasEnrichmentDiscoverer(string ecosystem) =>
        ecosystem.IsEcosystem(NuGetEcosystem.Key) || ecosystem.IsEcosystem(NpmEcosystem.Key);
}
