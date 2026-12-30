using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// Runs <c>ody scan</c>: runs the <see cref="ScanPipeline"/> for each tracked integration in scope, each in its own
/// DI scope. A re-scan is cheap, since the pipeline skips versions and transitions already stored. A failing
/// integration is logged and recorded and the loop moves on; the run then exits with
/// <see cref="ExitCodes.GeneralError"/> so CI can gate on it.
/// </summary>
[SuppressMessage("Major Code Smell", "S107", Justification =
    "Each dependency serves one step the handler runs; grouping them would only add a pass-through type.")]
internal sealed class ScanCommandHandler(
    ILogger<ScanCommandHandler> logger,
    OdysseyWorkspace workspace,
    ILocalStore store,
    TransitivePackageStore transitivePackages,
    TransitiveReportPass transitivePass,
    IEnumerable<IEcosystemDiscoverer> ecosystemDiscoverers,
    TrackedIntegrationScan trackedScan,
    ChangeReportStore changeReports,
    Ecosystems ecosystems)
{
    public async Task<int> RunAsync(
        bool noEnrichment,
        DiscoveryFilter filter,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(context);
        var steps = new CommandStep(logger, context, ScanCommand.Name);

        if (!filter.ValidateEcosystems(ecosystemDiscoverers, logger, $"ody {ScanCommand.Name}", out var problem))
        {
            return steps.Fail(ExitCodes.InvalidUsage, problem);
        }

        if (!steps.ExistsOrExplain(workspace))
        {
            WriteResult(context, new ScanOutcome(workspace.RepositoryRoot, [], [], 0, TransitiveScanSummary.None));
            return ExitCodes.Success;
        }

        var read = await ReadInventoryAsync(steps, cancellationToken).ConfigureAwait(false);
        if (read.Failed(out var exitCode))
        {
            return exitCode;
        }

        var scope = new ScanScope(filter, Online: !noEnrichment);
        try
        {
            return await ScanAsync(read.Value, scope, steps, context, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ScanProgressLines.ClearStatus(context);
        }
    }

    private sealed record StoredInventory(
        IReadOnlyList<InventoryEntry> Entries,
        IReadOnlyList<TransitivePackageRecord> Transitive,
        IReadOnlyList<string> LockedEcosystems);

    private sealed record ScanScope(DiscoveryFilter Filter, bool Online);

    /// <summary>Sets up the local store, then reads the integrations and the transitive packages.</summary>
    private async Task<StepResult<StoredInventory>> ReadInventoryAsync(
        CommandStep steps, CancellationToken cancellationToken)
    {
        var setUp = await steps
            .TryStoreAsync(workspace, "set up local store", store.InitializeAsync, cancellationToken)
            .ConfigureAwait(false);
        if (setUp.Failed(out var setUpExitCode))
        {
            return new StepResult<StoredInventory>(setUpExitCode, default!);
        }

        return await steps.TryStoreAsync(
            workspace,
            "read inventory",
            async ct => new StoredInventory(
                await store.ListIntegrationsAsync(ct).ConfigureAwait(false),
                await transitivePackages.ListAsync(ct).ConfigureAwait(false),
                await transitivePackages.ListLockedEcosystemsAsync(ct).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> ScanAsync(
        StoredInventory inventory,
        ScanScope scope,
        CommandStep steps,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        var (filter, online) = scope;
        var tracked = ScanTargets(inventory.Entries, filter);
        var transitive = UncoveredTransitive(inventory.Transitive, inventory.Entries, filter);

        var request = new TrackedIntegrationScan.Request(inventory.Entries, tracked, transitive, online);
        var scanned = await trackedScan.RunAsync(request, context, cancellationToken).ConfigureAwait(false);

        if (online && transitive.Count > 0)
        {
            ScanProgressLines.CheckingTransitive(context);
        }

        var (transitiveFailure, transitiveResult) = await steps.TryStoreBeforeResultAsync(
            workspace,
            "write transitive reports",
            ct => transitivePass.RunAsync(transitive, filter, checkAdvisories: online, ct),
            cancellationToken).ConfigureAwait(false);
        var transitiveWritten = transitiveFailure is null;
        var transitiveSummary = new TransitiveScanSummary(
            transitiveWritten ? transitiveResult : TransitiveScanResult.None,
            transitivePass.NoLockFile(tracked.Select(e => e.Ecosystem), inventory.LockedEcosystems));

        var (reportsFailure, openReports) = await steps.TryStoreBeforeResultAsync(
            workspace, "read open reports", changeReports.ListAsync, cancellationToken).ConfigureAwait(false);
        ScanProgressLines.ClearStatus(context);
        WriteResult(context, ToScanOutcome(scanned, transitiveSummary) with { OpenReports = openReports });
        var counts = ScanSummaryCounts.From(scanned.Results);
        ScanProgressLines.Done(
            context,
            counts.Scanned,
            counts.TotalReports + transitiveSummary.Result.Written,
            counts.Failed + (transitiveWritten ? 0 : 1));

        return reportsFailure
            ?? (scanned.AnyFailed || !transitiveWritten ? ExitCodes.GeneralError : ExitCodes.Success);
    }

    private ScanOutcome ToScanOutcome(TrackedIntegrationScan.Outcome scanned, TransitiveScanSummary transitive) =>
        new(workspace.RepositoryRoot, scanned.Results, scanned.DenialReports, scanned.PrunedReports, transitive)
        {
            ParkedSources = scanned.ParkedSources,
        };

    private static List<InventoryEntry> ScanTargets(IReadOnlyList<InventoryEntry> inventory, DiscoveryFilter filter) =>
        [.. inventory.Where(e => e.IsTracked && filter.Matches(e.Ecosystem, e.Identifier))];

    private List<TransitivePackageRecord> UncoveredTransitive(
        IReadOnlyList<TransitivePackageRecord> all, IReadOnlyList<InventoryEntry> inventory, DiscoveryFilter filter)
    {
        var covered = inventory
            .Where(e => e.IsTracked && !string.IsNullOrEmpty(e.ResolvedVersion))
            .Select(e => (e.Ecosystem, e.Identifier, e.ResolvedVersion!))
            .ToHashSet(TransitivePackages.KeyComparer(ecosystems.IdentifierComparer));

        return [.. all.Where(p => filter.Matches(p.Ecosystem, p.Identifier) && !covered.Contains((p.Ecosystem, p.Identifier, p.Version)))];
    }

    private static void WriteResult(OutputContext context, ScanOutcome outcome)
    {
        if (context.Format == OutputFormat.Json)
        {
            ScanJsonWriter.Write(context.Out, outcome, context.Pretty);
        }
        else
        {
            ScanTextWriter.Write(context, outcome);
        }
    }
}
