using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.ConsoleUi.Repl;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Discovery;

/// <summary>
/// A Spectre multi-select with one group per ecosystem. A checked integration is tracked. Untracking asks
/// for confirmation.
/// </summary>
public sealed class SpectreTrackingReviewPrompt(IAnsiConsole console) : ITrackingReviewPrompt
{
    public async Task<IReadOnlyList<TrackingChange>> RunAsync(
        TrackingReview review,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);

        ReplActivity.StopCurrent();

        if (review.Groups.Count == 0)
        {
            console.WriteLine("No integrations to review.");
            return [];
        }

        TrackingReviewTextWriter.WriteSummary(console, review);
        console.WriteLine();

        var prompt = new MultiSelectionPrompt<TrackingChoice>()
            .Title("Select integrations to [green]track[/]")
            .NotRequired()
            .PageSize(15)
            .MoreChoicesText("[grey](move up and down to see more integrations)[/]")
            .InstructionsText("[grey](press [blue]<space>[/] to toggle, [green]<enter>[/] to confirm)[/]")
            .UseConverter(choice => choice.Label);

        var trackedChoices = new List<TrackingChoice>();
        foreach (var group in review.Groups)
        {
            var children = group.Rows.Select(TrackingChoice.ForRow).ToList();
            prompt.AddChoiceGroup(TrackingChoice.ForGroup(group), children);
            trackedChoices.AddRange(children.Where(c => c.Row!.IsTracked));
        }

        foreach (var choice in trackedChoices)
            prompt.Select(choice);

        var selection = await prompt.ShowAsync(console, cancellationToken).ConfigureAwait(false);

        var trackedAfter = selection
            .Where(c => c.Row is not null)
            .Select(c => (c.Row!.Ecosystem, c.Row!.Identifier));
        var changes = review.ComputeChanges(trackedAfter);

        var untracking = changes.Count(c => !c.IsTracked);
        if (untracking > 0 &&
            !console.Confirm(
                $"{untracking} integration(s) will be untracked and no longer scanned for changes. Continue?"))
        {
            return [];
        }

        return changes;
    }
}
