using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>
/// The <c>ody handoff</c> command: writes the open change reports in scope as one Markdown document for a
/// coding agent, or as JSON. It changes nothing; the agent applies the changes.
/// </summary>
internal static class HandoffCommand
{
    public const string Name = "handoff";

    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = Name;

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var filterOptions = DiscoveryFilterOptions.Create(
            ecosystemDescription: "Ecosystem to hand off (nuget, npm). Repeatable. Omit for every ecosystem.",
            identifierDescription: "Identifier or glob (any case) of the integrations to hand off. Omit for every integration.");
        var allOption = new Option<bool>("--all", "-a")
        {
            Description = "Also include reports suppressed because their integration is frozen.",
        };

        var command = new Command(Name, "Prepare the open change reports in a scope as one document for a coding agent.")
        {
            allOption,
        };
        filterOptions.AddTo(command);

        host.SetInvocation(command, CommandLabel, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var includeSuppressed = parseResult.GetValue(allOption);

            var handler = invocation.Services.GetRequiredService<HandoffCommandHandler>();
            return await handler
                .RunAsync(invocation.Filter, includeSuppressed, invocation.Context, cancellationToken)
                .ConfigureAwait(false);
        }, filterOptions);

        return command;
    }
}
