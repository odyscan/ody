using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>
/// Runs <c>ody track</c> and <c>ody untrack</c>: sets <c>IsTracked</c> on the stored integrations in scope.
/// An untracked integration stays in the store; <c>scan</c> skips it.
/// </summary>
internal sealed class TrackingCommandHandler(
    ILogger<TrackingCommandHandler> logger,
    ILocalStore store,
    OdysseyWorkspace workspace,
    IEnumerable<IEcosystemDiscoverer> ecosystemDiscoverers)
{
    public async Task<int> RunAsync(
        bool tracked,
        DiscoveryFilter filter,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(context);

        var verb = tracked ? TrackCommand.Name : UntrackCommand.Name;
        var steps = new CommandStep(logger, context, verb);

        if (filter.IsUnrestricted)
        {
            logger.LogWarning("{Verb} rejected: no scope given.", verb);
            return steps.Fail(
                ExitCodes.InvalidUsage,
                $"pass --identifier, --ecosystem or both (use --identifier \"*\" to {verb} every integration).");
        }

        if (!filter.ValidateEcosystems(ecosystemDiscoverers, logger, $"ody {verb}", out var problem))
        {
            return steps.Fail(ExitCodes.InvalidUsage, problem);
        }
        var matchedStep = await steps
            .TryReadAsync(workspace, ct => store.ListIntegrationsAsync(filter, ct), cancellationToken).ConfigureAwait(false);
        if (matchedStep.Failed(out var matchedExitCode))
        {
            return matchedExitCode;
        }

        var matched = matchedStep.Value;

        var changed = matched
            .Where(e => e.IsTracked != tracked)
            .OrderBy(e => e.Ecosystem, StringComparer.Ordinal)
            .ThenBy(e => e.Identifier, StringComparer.Ordinal)
            .ToList();
        var patterns = filter.IdentifierPatterns.Select(p => TrackingPatternCount.Of(p, matched, tracked)).ToList();
        var outcome = new TrackingOutcome(tracked, filter, changed, matched.Count, matched.Count - changed.Count, patterns);

        if (changed.Count > 0)
        {
            var storeStep = await steps.TryStoreAsync(
                workspace, "update tracking state",
                ct => store.SetTrackingAsync(changed.Select(e => e.Id).ToList(), tracked, ct),
                cancellationToken).ConfigureAwait(false);
            if (storeStep.Failed(out var storeExitCode))
            {
                return storeExitCode;
            }

            var updated = storeStep.Value;

            if (updated != changed.Count)
            {
                logger.LogWarning(
                    "{Verb} expected to change {Expected} integration(s) but the store updated {Updated}; the local store changed meanwhile.",
                    verb, changed.Count, updated);
            }

            logger.LogInformation(
                "{Verb} changed {Changed} integration(s); {Already} were already set.",
                verb, changed.Count, outcome.AlreadyInState);
        }

        if (context.Format == OutputFormat.Json)
        {
            TrackingJsonWriter.Write(context.Out, verb, outcome, context.Pretty);
        }
        else
        {
            TrackingTextWriter.Write(context, outcome);
        }

        return ExitCodes.Success;
    }
}
