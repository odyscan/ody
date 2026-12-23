using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>The <c>ody report show</c> subcommand: prints the digest, or with <c>--full</c> the whole report, in scope.</summary>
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
            identifierDescription: "Identifier or glob (any case) of the integration to show reports for, instead of naming the package.");

        var fullOption = new Option<bool>("--full")
        {
            Description = "Show every version and its notes, instead of the digest.",
        };

        var packageArgument = new Argument<string?>("package")
        {
            Description = "The package as ecosystem:name (npm:aws-sdk), or a name in any ecosystem. The name may be a glob.",
            Arity = ArgumentArity.ZeroOrOne,
        };

        var command = new Command(Name, "Print the digest of the open change report(s) for one integration.")
        {
            packageArgument,
            fullOption,
        };
        filterOptions.AddTo(command);

        host.SetInvocation(command, CommandLabel, workspace: true, async (invocation, parseResult, cancellationToken) =>
        {
            var package = parseResult.GetValue(packageArgument);
            var filter = invocation.Filter;
            if (package is not null)
            {
                if (!filter.IsUnrestricted)
                {
                    return invocation.Context.Fail(
                        CommandLabel, ExitCodes.InvalidUsage, "name the package or use --ecosystem/--identifier, not both.");
                }

                if (!TryParsePackage(package, out filter))
                {
                    return invocation.Context.Fail(
                        CommandLabel, ExitCodes.InvalidUsage, $"'{package}' names no package; give ecosystem:name, like npm:aws-sdk, or a name.");
                }
            }

            if (filter.IdentifierPatterns.Count == 0)
            {
                return invocation.Context.Fail(
                    CommandLabel, ExitCodes.InvalidUsage,
                    $"name a package: {invocation.Context.Suggestion("report show npm:aws-sdk")}, or -i <name>; "
                    + $"{invocation.Context.QuotedSuggestion("report list")} shows what is open.");
            }

            var handler = invocation.Services.GetRequiredService<ReportShowCommandHandler>();
            return await handler
                .RunAsync(filter, invocation.Context, parseResult.GetValue(fullOption), cancellationToken)
                .ConfigureAwait(false);
        }, filterOptions);

        return command;
    }

    /// <summary>Reads <c>ecosystem:name</c> or a bare name, split on the first colon. Neither half may be blank.</summary>
    private static bool TryParsePackage(string package, out DiscoveryFilter filter)
    {
        var colon = package.IndexOf(':', StringComparison.Ordinal);
        var ecosystem = colon < 0 ? string.Empty : package[..colon].Trim();
        var name = (colon < 0 ? package : package[(colon + 1)..]).Trim();
        filter = new DiscoveryFilter(ecosystem.Length == 0 ? [] : [ecosystem], name);
        return name.Length > 0 && (colon < 0 || ecosystem.Length > 0);
    }
}
