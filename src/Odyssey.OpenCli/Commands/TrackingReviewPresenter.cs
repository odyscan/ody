using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands;

/// <summary>
/// Shows the tracking review for <c>ody discover</c> and <c>ody manage</c>. An interactive text run opens the
/// prompt and saves the user's edits; a <c>--json</c> run writes JSON; any other run prints the summary.
/// </summary>
internal sealed class TrackingReviewPresenter(
    ITrackingReviewPrompt prompt,
    ILocalStore store,
    OdysseyWorkspace workspace)
{
    /// <summary>
    /// Renders the review; returns <see cref="ExitCodes.IoError"/> when saving the user's edits fails. The
    /// step's label is the verb named in error messages and in the JSON, e.g. <c>discover</c>.
    /// </summary>
    public async Task<int> PresentAsync(
        TrackingReview review,
        OutputContext context,
        CommandStep step,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentException.ThrowIfNullOrWhiteSpace(step.Label);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Interactive && context.Format == OutputFormat.Text)
        {
            var changes = await prompt.RunAsync(review, cancellationToken).ConfigureAwait(false);
            var stored = await step.TryStoreAsync(
                workspace, "update tracking state",
                ct => store.ApplyTrackingChangesAsync(changes, ct),
                cancellationToken).ConfigureAwait(false);
            if (stored.Failed(out var storedExitCode))
            {
                return storedExitCode;
            }
        }
        else if (context.Format == OutputFormat.Json)
        {
            TrackingReviewJsonWriter.Write(context.Out, step.Label, workspace.RepositoryRoot, review, context.Pretty);
        }
        else
        {
            TrackingReviewTextWriter.Write(context.CreateConsole(), review);
        }

        return ExitCodes.Success;
    }
}
