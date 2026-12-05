using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Manage;

/// <summary>
/// Runs <c>ody manage</c>: shows the stored inventory in the tracking review, every row unchanged. Interactive
/// runs save the user's edits; other runs print the current state.
/// </summary>
internal sealed class ManageCommandHandler(
    ILogger<ManageCommandHandler> logger,
    OdysseyWorkspace workspace,
    ILocalStore store,
    IEnumerable<IEcosystemDiscoverer> ecosystemDiscoverers,
    TrackingReviewPresenter presenter)
{
    public async Task<int> RunAsync(
        DiscoveryFilter filter,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(context);

        var steps = new CommandStep(logger, context, ManageCommand.Name);
        if (!filter.ValidateEcosystems(ecosystemDiscoverers, logger, $"ody {ManageCommand.Name}", out var problem))
        {
            return steps.Fail(ExitCodes.InvalidUsage, problem);
        }
        var baselineStep = await steps
            .TryReadAsync(workspace, ct => store.LoadBaselineAsync(filter, ct), cancellationToken).ConfigureAwait(false);
        if (baselineStep.Failed(out var baselineExitCode))
        {
            return baselineExitCode;
        }

        var baseline = baselineStep.Value;

        var review = TrackingReviewBuilder.BuildFromPersisted(baseline);

        return await presenter.PresentAsync(review, context, steps, cancellationToken).ConfigureAwait(false);
    }
}
