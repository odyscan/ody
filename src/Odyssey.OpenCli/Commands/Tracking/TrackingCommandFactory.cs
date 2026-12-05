using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>Builds <c>track</c> and <c>untrack</c>, which differ only in wording and target state.</summary>
internal static class TrackingCommandFactory
{
    public static Command Create(CommandHost host, string name, string description, bool tracked)
    {
        ArgumentNullException.ThrowIfNull(host);

        var filterOptions = DiscoveryFilterOptions.Create(
            "Only these ecosystems (e.g. nuget, npm). Repeatable.",
            "Only integrations whose identifier matches a glob (* and ?, any case), e.g. \"Microsoft.*\". " +
            "Use \"*\" for every integration.");

        var command = new Command(name, description)
        {
            filterOptions.Ecosystem,
            filterOptions.Identifier,
        };

        host.SetInvocation(command, name, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var handler = invocation.Services.GetRequiredService<TrackingCommandHandler>();
            return await handler
                .RunAsync(tracked, invocation.Filter, invocation.Context, cancellationToken)
                .ConfigureAwait(false);
        }, filterOptions);

        return command;
    }
}
