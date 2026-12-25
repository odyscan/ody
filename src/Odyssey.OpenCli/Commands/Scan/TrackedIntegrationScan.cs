using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.GitHubTokens;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The part of <c>ody scan</c> that scans the tracked integrations: the online pre-pass, one pipeline run per
/// integration in its own DI scope, several at once, the credential denials, the pruning of adopted reports and the
/// parked sources.
/// </summary>
[SuppressMessage("Major Code Smell", "S107", Justification =
    "Each dependency serves one step the handler runs; grouping them would only add a pass-through type.")]
internal sealed class TrackedIntegrationScan(
    ILogger<ScanCommandHandler> logger,
    IServiceScopeFactory scopeFactory,
    ILocalStore store,
    EnrichmentSourceBackfill enrichmentBackfill,
    FeedCredentialResolver credentialResolver,
    AmbientGitHubTokenReader gitHubTokenReader,
    ReportPruner pruner)
{
    internal const int IntegrationsAtOnce = 8;

    /// <summary>What the scan of the tracked integrations found.</summary>
    /// <param name="Results">One per tracked integration, flagged where a feed's credential was withheld.</param>
    /// <param name="DenialReports">One report per host whose credential was withheld.</param>
    /// <param name="PrunedReports">How many reports an adopted upgrade made stale.</param>
    /// <param name="ParkedSources">The sources the scans parked, summed over integrations.</param>
    internal sealed record Outcome(
        IReadOnlyList<ScanIntegrationResult> Results,
        IReadOnlyList<CredentialDenialReport> DenialReports,
        int PrunedReports,
        IReadOnlyList<ParkedSourceSummary> ParkedSources)
    {
        public bool AnyFailed => Results.Any(r => r.IsFailed);
    }

    /// <summary>What to scan.</summary>
    /// <param name="Inventory">The whole inventory, for pruning.</param>
    /// <param name="Tracked">The tracked integrations to scan.</param>
    /// <param name="Transitive">The transitive packages the online pre-pass checks for advisories.</param>
    /// <param name="Online">Whether to go online for enrichment and advisories.</param>
    internal sealed record Request(
        IReadOnlyList<InventoryEntry> Inventory,
        IReadOnlyList<InventoryEntry> Tracked,
        IReadOnlyList<TransitivePackageRecord> Transitive,
        bool Online);

    public async Task<Outcome> RunAsync(Request request, OutputContext context, CancellationToken cancellationToken)
    {
        var (inventory, tracked, transitive, online) = request;
        await credentialResolver.ResolveFeedsAsync(tracked, store.ListOccurrencesAsync, cancellationToken).ConfigureAwait(false);
        if (online)
        {
            await RunOnlinePrePassAsync(tracked, transitive, context, cancellationToken).ConfigureAwait(false);
        }

        var results = await ScanAllAsync(tracked, checkAdvisories: online, context, cancellationToken).ConfigureAwait(false);

        var denials = credentialResolver.Denials;
        var denialReports = BuildDenialReports(denials, tracked);
        results = MarkDeniedIntegrations(results, denials);

        var failedScans = FailedEntries(results);

        var prunedReports = await pruner.PruneAdoptedAsync(inventory, failedScans, cancellationToken).ConfigureAwait(false);

        var parkedSources = await ParkedSourceSummary.FromAsync(results, gitHubTokenReader).ConfigureAwait(false);
        return new Outcome(results, denialReports, prunedReports, parkedSources);
    }

    private async Task<List<ScanIntegrationResult>> ScanAllAsync(
        IReadOnlyList<InventoryEntry> tracked, bool checkAdvisories, OutputContext context, CancellationToken cancellationToken)
    {
        var results = new ScanIntegrationResult[tracked.Count];
        var running = new RunningIntegrations(tracked, context);

        await Parallel.ForEachAsync(
            tracked,
            new ParallelOptions { MaxDegreeOfParallelism = IntegrationsAtOnce, CancellationToken = cancellationToken },
            async (_, ct) =>
            {
                var index = running.StartNext();
                results[index] = await ScanOneAsync(tracked[index], checkAdvisories, running, ct).ConfigureAwait(false);
                running.End(index);
            }).ConfigureAwait(false);

        return [.. results];
    }

    private static List<InventoryEntry> FailedEntries(IEnumerable<ScanIntegrationResult> results) =>
        [.. results.Where(r => r.IsFailed).Select(r => r.Entry)];

    private async Task RunOnlinePrePassAsync(
        IReadOnlyList<InventoryEntry> tracked,
        IReadOnlyList<TransitivePackageRecord> transitive,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        await enrichmentBackfill.RunAsync(
            tracked,
            DateTime.UtcNow,
            (entry, ct) => credentialResolver.ResolveForAsync(entry, store.ListOccurrencesAsync, ct),
            context,
            cancellationToken).ConfigureAwait(false);

        ScanProgressLines.CheckingAdvisories(context);
        using var advisoryScope = scopeFactory.CreateScope();
        var advisoryPass = advisoryScope.ServiceProvider.GetRequiredService<AdvisoryScanPass>();
        await advisoryPass.RunAsync(tracked, transitive, DateTime.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    private static (string Ecosystem, string FeedUrl) FeedKey(InventoryEntry entry) =>
        (entry.Ecosystem, entry.ResolvedFeedUrl);

    private static (string Ecosystem, string FeedUrl) FeedKey(DeniedFeed denied) =>
        (denied.Ecosystem, denied.FeedUrl);

    private static List<ScanIntegrationResult> MarkDeniedIntegrations(
        List<ScanIntegrationResult> results, IReadOnlyCollection<DeniedFeed> denied)
    {
        if (denied.Count == 0)
        {
            return results;
        }

        var deniedFeeds = denied.Select(FeedKey).ToHashSet();
        return [.. results.Select(r => r with { CredentialWithheld = deniedFeeds.Contains(FeedKey(r.Entry)) })];
    }

    private static IReadOnlyList<CredentialDenialReport> BuildDenialReports(
        IReadOnlyCollection<DeniedFeed> denied, IReadOnlyList<InventoryEntry> tracked)
    {
        if (denied.Count == 0)
        {
            return [];
        }

        var identifiersByFeed = tracked.ToLookup(FeedKey, entry => entry.Identifier);

        return
        [
            .. denied
                .GroupBy(d => d.Denial.Host, StringComparer.OrdinalIgnoreCase)
                .Select(group => new CredentialDenialReport(
                    Representative(group),
                    [.. group
                        .SelectMany(d => identifiersByFeed[FeedKey(d)])
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)]))
                .OrderBy(report => report.Denial.Host, StringComparer.Ordinal),
        ];
    }

    private static CredentialDenial Representative(IEnumerable<DeniedFeed> group) =>
        group
            .Select(d => d.Denial)
            .OrderBy(d => d.DeclaringConfigPath, StringComparer.Ordinal)
            .ThenBy(d => d.Reason)
            .First();

    private async Task<ScanIntegrationResult> ScanOneAsync(
        InventoryEntry entry,
        bool checkAdvisories,
        RunningIntegrations running,
        CancellationToken cancellationToken)
    {
        var progress = new CapturingScanProgressReporter();

        await using var scope = scopeFactory.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<ScanPipeline>();

        try
        {
            var result = await pipeline
                .ExecuteScanAsync(entry.Id, progress, checkAdvisories, cancellationToken)
                .ConfigureAwait(false);
            return Completed(entry, progress, result);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failed(entry, progress, ex, running);
        }
    }

    private static ScanIntegrationResult Completed(
        InventoryEntry entry, CapturingScanProgressReporter progress, ReportWriteResult result) =>
        new(
            entry,
            progress.VersionsFound,
            result.Written,
            result.Suppressed,
            result.Overrides,
            result.NotChecked,
            result.Vulnerable,
            progress.HasFailed ? ScanIntegrationStatus.Failed : ScanIntegrationStatus.Ok,
            progress.FailureMessage ?? string.Empty)
        {
            Parked = progress.Parked,
            VersionsWithoutNotes = progress.VersionsWithoutNotes,
            NotesRecovered = progress.NotesRecovered,
            NotesUpgraded = progress.NotesUpgraded,
            ReportsUpdated = result.Updated,
        };

    /// <summary>Logs the failure, writes it to <paramref name="running"/>, and returns the failed result.</summary>
    private ScanIntegrationResult Failed(
        InventoryEntry entry, CapturingScanProgressReporter progress, Exception ex, RunningIntegrations running)
    {
        logger.LogError(
            ex,
            "Scan failed for {Ecosystem}/{Name} (id: {IntegrationId}).",
            entry.Ecosystem,
            entry.Identifier,
            entry.Id);
        var message = string.IsNullOrWhiteSpace(ex.Message) ? $"{ex.GetType().Name} with no message" : ex.Message;
        running.WriteFailure(entry, message);
        return new ScanIntegrationResult(
            entry,
            progress.VersionsFound,
            progress.ReportsCreated,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: 0,
            ScanIntegrationStatus.Failed,
            message);
    }
}
