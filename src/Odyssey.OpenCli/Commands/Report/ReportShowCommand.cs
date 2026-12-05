using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>The <c>ody report show</c> subcommand: prints the Markdown of the reports in scope.</summary>
internal static class ReportShowCommand
{
    public const string Name = "show";

    /// <summary>The <c>command</c> value in the JSON envelope.</summary>
    public const string CommandLabel = "report show";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var filterOptions = DiscoveryFilterOptions.Create(
            ecosystemDescription: "Ecosystem of the integration to show (nuget, npm). Repeatable.",
            identifierDescription: "Identifier or glob (any case) of the integration to show reports for. Required.");

        var command = new Command(Name, "Print the Markdown of the open change report(s) for one integration.");
        filterOptions.AddTo(command);

        host.SetInvocation(command, CommandLabel, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            if (invocation.Filter.IdentifierPatterns.Count == 0)
            {
                return invocation.Context.Fail(
                    CommandLabel, ExitCodes.InvalidUsage, "--identifier is required; use 'ody report list' to see what is open.");
            }

            var handler = invocation.Services.GetRequiredService<ReportShowCommandHandler>();
            return await handler
                .RunAsync(invocation.Filter, invocation.Context, cancellationToken)
                .ConfigureAwait(false);
        }, filterOptions);

        return command;
    }
}
