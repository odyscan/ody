using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Discover;

/// <summary>
/// The <c>ody discover</c> subcommand: finds the NuGet and npm manifests in the repository and saves the
/// inventory to <c>.ody/ody.db</c>.
/// </summary>
internal static class DiscoverCommand
{
    public const string Name = "discover";

    public static Command Create(CommandHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var filterOptions = DiscoveryFilterOptions.Create(
            "Only discover these ecosystems (e.g. nuget, npm). Repeatable. Omit to discover all.",
            "Only discover integrations whose identifier matches a glob (* and ?, any case), e.g. \"Microsoft.*\".");

        var pruneOption = new Option<bool>("--prune")
        {
            Description = "Delete integrations this run no longer finds (within the scope). Off by default; a plain discover never deletes a whole integration.",
        };

        var untrackAbsentOption = new Option<bool>("--untrack-absent")
        {
            Description = "Keep integrations this run no longer finds (within the scope), but stop scanning them. Cannot be used with --prune.",
        };

        var command = new Command(Name, "Find the NuGet and npm dependencies listed in the repository's manifest files.")
        {
            filterOptions.Ecosystem,
            filterOptions.Identifier,
            pruneOption,
            untrackAbsentOption,
        };

        host.SetInvocation(command, Name, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var prune = parseResult.GetValue(pruneOption);
            var untrackAbsent = parseResult.GetValue(untrackAbsentOption);

            var options = new DiscoverOptions(prune, untrackAbsent);

            var handler = invocation.Services.GetRequiredService<DiscoverCommandHandler>();
            return await handler.RunAsync(options, invocation.Filter, invocation.Context, cancellationToken).ConfigureAwait(false);
        }, filterOptions);

        return command;
    }
}
