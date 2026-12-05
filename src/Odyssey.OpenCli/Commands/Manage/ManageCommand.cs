using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Manage;

/// <summary>
/// The <c>ody manage</c> subcommand: opens the tracking review over the stored integrations, without walking
/// the repository. Takes the same <c>--ecosystem</c> / <c>--identifier</c> filters as <c>discover</c>.
/// </summary>
internal static class ManageCommand
{
    public const string Name = "manage";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var filterOptions = DiscoveryFilterOptions.Create(
            "Only review these ecosystems (e.g. nuget, npm). Repeatable. Omit to review all.",
            "Only review integrations whose identifier matches a glob (* and ?, any case), e.g. \"Microsoft.*\".");

        var command = new Command(Name, "Review integrations and choose which to watch for changes.")
        {
            filterOptions.Ecosystem,
            filterOptions.Identifier,
        };

        host.SetInvocation(command, Name, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var handler = invocation.Services.GetRequiredService<ManageCommandHandler>();
            return await handler
                .RunAsync(invocation.Filter, invocation.Context, cancellationToken)
                .ConfigureAwait(false);
        }, filterOptions);

        return command;
    }
}
