using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery.Models;
using Odyssey.Orchestration.Discovery.Services;

namespace Odyssey.OpenCli.Commands.Discover;

/// <summary>
/// Runs <c>ody discover</c>: runs the discovery engine on the repository and saves the integrations it
/// finds. A plain run never deletes an integration; <c>--prune</c> opts in to that.
/// </summary>
[SuppressMessage("Major Code Smell", "S107", Justification =
    "Each dependency serves one step the handler runs; grouping them would only add a pass-through type.")]
internal sealed class DiscoverCommandHandler(
    ILogger<DiscoverCommandHandler> logger,
    OdysseyWorkspace workspace,
    ILocalStore store,
    IDiscoveryEngine engine,
    IEnumerable<IEcosystemDiscoverer> ecosystemDiscoverers,
    TrackingReviewPresenter presenter,
    DiscoveryPersistence persistence)
{
    public async Task<int> RunAsync(
        DiscoverOptions options,
        DiscoveryFilter filter,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(context);
        var steps = new CommandStep(logger, context, DiscoverCommand.Name);

        if (await SetUpAsync(steps, options, filter, cancellationToken).ConfigureAwait(false)
            is { } setUpExitCode)
        {
            return setUpExitCode;
        }

        var runTimestamp = DateTime.UtcNow;

        var discovered = await DiscoverAsync(steps, filter, cancellationToken).ConfigureAwait(false);
        if (discovered.Failed(out var discoverExitCode))
        {
            return discoverExitCode;
        }

        var run = new DiscoverRun(steps, options, filter, context, runTimestamp);
        return await SaveAndReviewAsync(run, discovered.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The exit code when the flags are wrong or the store can't be set up; otherwise <c>null</c>.</summary>
    private async Task<int?> SetUpAsync(
        CommandStep steps,
        DiscoverOptions options,
        DiscoveryFilter filter,
        CancellationToken cancellationToken)
    {
        if (UsageProblem(options, filter) is { } problem)
        {
            return steps.Fail(ExitCodes.InvalidUsage, problem);
        }

        var setUp = await steps.TryStoreAsync(workspace, "set up local store", store.InitializeAsync, cancellationToken)
            .ConfigureAwait(false);
        return setUp.Failed(out var setUpExitCode) ? setUpExitCode : null;
    }

    private async Task<int> SaveAndReviewAsync(
        DiscoverRun run, RepositoryDiscovery discovery, CancellationToken cancellationToken)
    {
        var baselineStep = await run.Steps.TryStoreAsync(
            workspace, "read local store", ct => store.LoadBaselineAsync(run.Filter, ct), cancellationToken)
            .ConfigureAwait(false);
        if (baselineStep.Failed(out var baselineExitCode))
        {
            return baselineExitCode;
        }

        var saved = await persistence.SaveAsync(run.Steps, discovery, run.Filter, run.Stamp, cancellationToken)
            .ConfigureAwait(false);
        if (saved.Failed(out var savedExitCode))
        {
            return savedExitCode;
        }

        var absentStep = await CleanUpAbsentAsync(run, discovery, cancellationToken).ConfigureAwait(false);
        if (absentStep.Failed(out var absentExitCode))
        {
            return absentExitCode;
        }

        var review = TrackingReviewBuilder.Build(discovery.Integrations, baselineStep.Value.After(absentStep.Value));
        return await PresentAndEnrichAsync(run, review, saved.Value, cancellationToken).ConfigureAwait(false);
    }

    private async Task<StepResult<AbsentOutcome>> CleanUpAbsentAsync(
        DiscoverRun run, RepositoryDiscovery discovery, CancellationToken cancellationToken)
    {
        var absentStep = await run.Steps.TryStoreAsync(
            workspace,
            "clean up absent integrations",
            ct => ReconcileAbsentAsync(run, discovery, ct),
            cancellationToken).ConfigureAwait(false);
        if (absentStep.Failed(out _))
        {
            logger.LogWarning(
                "This run's integrations were saved, but absent integrations were not cleaned up; old rows remain.");
        }

        return absentStep;
    }

    private async Task<int> PresentAndEnrichAsync(
        DiscoverRun run,
        TrackingReview review,
        IReadOnlyList<InventoryEntry> saved,
        CancellationToken cancellationToken)
    {
        var presentationCode = await presenter
            .PresentAsync(review, run.Context, run.Steps, cancellationToken)
            .ConfigureAwait(false);
        if (presentationCode != ExitCodes.Success)
        {
            return presentationCode;
        }

        if (!run.Options.NoEnrichment)
        {
            await persistence.BackfillEnrichmentSourcesAsync(saved, run.Stamp, cancellationToken)
                .ConfigureAwait(false);
        }

        return ExitCodes.Success;
    }

    private string? UsageProblem(DiscoverOptions options, DiscoveryFilter filter)
    {
        if (options.Conflicts)
        {
            logger.LogWarning("discover rejected --prune with --untrack-absent; they conflict.");
            return "--prune and --untrack-absent cannot be used together; pick one.";
        }

        return filter.ValidateEcosystems(ecosystemDiscoverers, logger, $"ody {DiscoverCommand.Name}", out var problem)
            ? null
            : problem;
    }

    /// <summary>The engine's findings, or a failure when the repository can't be read.</summary>
    private async Task<StepResult<RepositoryDiscovery>> DiscoverAsync(
        CommandStep steps, DiscoveryFilter filter, CancellationToken cancellationToken)
    {
        try
        {
            return new StepResult<RepositoryDiscovery>(null, await engine
                .DiscoverAsync(
                    new DiscoveryRequest { Source = workspace.RepositoryRoot, Filter = filter },
                    cancellationToken)
                .ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Discovery failed while scanning '{Workspace}'.", workspace.RepositoryRoot);
            return new StepResult<RepositoryDiscovery>(
                steps.Fail(ExitCodes.IoError, $"failed to scan repository: {ex.Message}"), default!);
        }
    }

    private async Task<AbsentOutcome> ReconcileAbsentAsync(
        DiscoverRun run, RepositoryDiscovery discovery, CancellationToken cancellationToken)
    {
        var stored = await store.ListIntegrationsAsync(run.Filter, cancellationToken).ConfigureAwait(false);
        var absent = stored.AbsentFrom(
            discovery.Integrations, discovery.FailedManifestEcosystems, run.Filter, s => (s.Ecosystem, s.Identifier));
        if (absent.Count == 0)
        {
            return AbsentOutcome.None;
        }

        var resolution = run.Options.AbsentResolution;

        var keys = absent.Select(a => (a.Ecosystem, a.Identifier)).ToList();
        await ResolveAbsentAsync(resolution, absent, run.Context, cancellationToken).ConfigureAwait(false);

        return new AbsentOutcome(resolution, keys);
    }

    private async Task ResolveAbsentAsync(
        AbsentResolution resolution,
        IReadOnlyList<InventoryEntry> absent,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        var ids = absent.Select(a => a.Id).ToList();
        switch (resolution)
        {
            case AbsentResolution.Prune:
                await PruneAsync(ids, context.Error, cancellationToken).ConfigureAwait(false);
                break;

            case AbsentResolution.Untrack:
                await UntrackAsync(ids, context.Error, cancellationToken).ConfigureAwait(false);
                break;

            case AbsentResolution.Ignore:
            default:
                ExplainKept(absent.Count, context);
                break;
        }
    }

    private async Task PruneAsync(IReadOnlyCollection<Guid> ids, TextWriter error, CancellationToken cancellationToken)
    {
        var pruned = await store.DeleteIntegrationsAsync(ids, cancellationToken).ConfigureAwait(false);
        if (pruned > 0)
        {
            logger.LogInformation("Removed {Pruned} integration(s) no longer in the code.", pruned);
            error.WriteLine($"ody discover: removed {pruned} integration(s) no longer in the code.");
        }
    }

    private async Task UntrackAsync(
        IReadOnlyCollection<Guid> ids, TextWriter error, CancellationToken cancellationToken)
    {
        var untracked = await store.SetTrackingAsync(ids, tracked: false, cancellationToken).ConfigureAwait(false);
        if (untracked > 0)
        {
            logger.LogInformation("Stopped tracking {Untracked} integration(s) no longer in the code.", untracked);
            error.WriteLine($"ody discover: stopped tracking {untracked} integration(s) no longer in the code.");
        }
    }

    private static void ExplainKept(int absentCount, OutputContext context)
    {
        if (!context.Interactive)
        {
            context.Error.WriteLine(
                $"ody discover: {absentCount} integration(s) are in the store but no longer in the code. " +
                "Pass --prune to remove them or --untrack-absent to stop scanning them. " +
                "Otherwise they stay tracked.");
        }
    }

    private sealed record DiscoverRun(
        CommandStep Steps, DiscoverOptions Options, DiscoveryFilter Filter, OutputContext Context, DateTime Stamp);
}
