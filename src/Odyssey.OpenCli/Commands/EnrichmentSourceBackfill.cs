using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Services;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// Finds and saves the enrichment sources (GitHub Releases, changelog, RSS) of integrations that have none yet.
/// Used by <c>discover</c> after its report and by <c>scan</c> before it polls. Best effort: the pass has a time
/// budget, a failure on one integration is logged and skipped, and an unresolved one keeps a null stamp and is
/// retried on the next run.
/// </summary>
internal sealed class EnrichmentSourceBackfill(
    ILogger<EnrichmentSourceBackfill> logger,
    ILocalStore store,
    IServiceScopeFactory scopeFactory)
{
    private static readonly TimeSpan ResolveBudget = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Resolves sources for each candidate that needs them, and saves those that found any, recording
    /// <paramref name="stamp"/> as their discovered-at time. <paramref name="credentialFor"/> gives an entry's feed
    /// credential. Only <c>scan</c> passes one, so after <c>discover</c> a private-feed package stays unstamped until
    /// the next scan.
    /// </summary>
    public async Task RunAsync(
        IReadOnlyList<InventoryEntry> candidates,
        DateTime stamp,
        CancellationToken cancellationToken,
        Func<InventoryEntry, CancellationToken, Task<AuthCredential>>? credentialFor = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var pending = candidates.Where(NeedsResolution).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(ResolveBudget);

        await using var scope = scopeFactory.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<EnrichmentSourceResolver>();

        foreach (var entry in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var credential = credentialFor is null
                    ? AuthCredential.None
                    : await credentialFor(entry, budget.Token).ConfigureAwait(false);
                var sources = await resolver
                    .ResolveAsync(entry.Ecosystem, entry.Identifier, entry.ResolvedFeedUrl, credential, budget.Token)
                    .ConfigureAwait(false);

                if (sources.Count > 0)
                {
                    await store.SaveEnrichmentSourcesAsync(entry.Id, sources, stamp, cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    logger.LogDebug(
                        "Found no enrichment sources for {Ecosystem}/{Name}; the next run tries again.",
                        entry.Ecosystem,
                        entry.Identifier);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (budget.IsCancellationRequested)
            {
                logger.LogWarning(
                    "Finding enrichment sources hit its {Budget} time limit; the next run does the rest.",
                    ResolveBudget);
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Failed to find enrichment sources for {Ecosystem}/{Name}; the next run tries again.",
                    entry.Ecosystem,
                    entry.Identifier);
            }
        }
    }

    private static bool NeedsResolution(InventoryEntry entry) =>
        entry.EnrichmentSourcesDiscoveredAt is null
        && HasEnrichmentDiscoverer(entry.Ecosystem)
        && !string.IsNullOrEmpty(entry.ResolvedFeedUrl);

    private static bool HasEnrichmentDiscoverer(string ecosystem) =>
        ecosystem.IsEcosystem(NuGetEcosystem.Key) || ecosystem.IsEcosystem(NpmEcosystem.Key);
}
