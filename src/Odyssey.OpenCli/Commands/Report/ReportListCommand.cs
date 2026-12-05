using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>The <c>ody report list</c> subcommand: lists the open change reports.</summary>
internal static class ReportListCommand
{
    public const string Name = "list";

    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = "report list";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var allOption = new Option<bool>("--all", "-a")
        {
            Description = "Also include reports suppressed because their integration is frozen.",
        };

        var command = new Command(Name, "List the open change reports in the local workspace.")
        {
            allOption,
        };

        host.SetInvocation(command, CommandLabel, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var includeSuppressed = parseResult.GetValue(allOption);

            var handler = invocation.Services.GetRequiredService<ReportListCommandHandler>();
            return await handler
                .RunAsync(includeSuppressed, invocation.Context, cancellationToken)
                .ConfigureAwait(false);
        });

        return command;
    }
}
