using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>
/// Renders the <c>ody track</c> / <c>ody untrack</c> result: the integrations that changed, and how many
/// were already in the requested state.
/// </summary>
internal static class TrackingTextWriter
{
    public static void Write(OutputContext context, TrackingOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outcome);

        var console = context.CreateConsole();
        var state = outcome.Tracked ? "tracked" : "untracked";

        if (outcome.MatchedCount == 0)
        {
            console.WriteLine($"No integrations matched {DescribeScope(outcome.Filter)}.");
            context.Out.Flush();
            return;
        }

        if (outcome.Changed.Count == 0)
        {
            console.WriteLine($"All {outcome.MatchedCount} matched integration(s) were already {state}.");
            context.Out.Flush();
            return;
        }

        var pastVerb = outcome.Tracked ? "Tracked" : "Untracked";
        console.WriteLine($"{pastVerb} {outcome.Changed.Count} integration(s):");

        var table = context.NewTable("Ecosystem", "Name");
        foreach (var integration in outcome.Changed)
        {
            table.AddEscapedRow(integration.Ecosystem, integration.Identifier);
        }

        console.Write(table);

        if (outcome.AlreadyInState > 0)
        {
            console.WriteLine($"({outcome.AlreadyInState} already {state})");
        }

        context.Out.Flush();
    }

    private static string DescribeScope(DiscoveryFilter filter)
    {
        var parts = new List<string>();
        if (filter.IdentifierPatterns.Count > 0)
        {
            parts.Add("identifier " + string.Join(" or ", filter.IdentifierPatterns.Select(p => $"'{p}'")));
        }
        if (filter.Ecosystems.Count > 0)
        {
            parts.Add($"ecosystem {string.Join("/", filter.Ecosystems)}");
        }
        return parts.Count > 0 ? string.Join(", ", parts) : "the given scope";
    }
}
