using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using System.Text.Json;
using System.Text.Json.Nodes;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Commands.Details;
using Odyssey.OpenCli.Commands.Discover;
using Odyssey.OpenCli.Commands.Handoff;
using Odyssey.OpenCli.Commands.Manage;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Commands.Search;
using Odyssey.OpenCli.Commands.Tracking;
using Odyssey.OpenCli.Commands.Trust;
using Odyssey.OpenCli.Logging;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Repl;
using Odyssey.OpenCli.Skills;

namespace Odyssey.OpenCli;

/// <summary>Builds the <c>ody</c> command tree.</summary>
internal static class CliBootstrapper
{
    /// <summary>Description shown at the top of <c>ody --help</c>.</summary>
    public const string Description =
        "ody - finds changes in your NuGet and npm dependencies. Runs on your machine.";

    /// <summary>One JSON document per line, for <c>--json</c>, so tools like <c>jq -c</c> can stream it.</summary>
    internal static readonly JsonSerializerOptions CompactJson = new() { WriteIndented = false };

    internal static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    public static RootCommand BuildRootCommand() => BuildRootCommand(RunLogFolder.UserDirectory);

    internal static RootCommand BuildRootCommand(string userLogDirectory) =>
        BuildRootCommand(replLauncher: null, userLogDirectory);

    /// <summary>
    /// Builds the root command. With a launcher, a bare <c>ody</c> in text mode starts the REPL; otherwise it
    /// prints tool status. <paramref name="verbose"/> makes <c>--verbose</c> the default for every command, so
    /// <c>ody --verbose</c> reaches each line typed in the REPL. <paramref name="interactive"/> marks the REPL's
    /// tree, whose commands may use colour and prompt. <paramref name="stdoutIsTerminal"/> lets text output use color.
    /// </summary>
    internal static RootCommand BuildRootCommand(
        IReplLauncher? replLauncher,
        string userLogDirectory,
        bool verbose = false,
        bool interactive = false,
        bool stdoutIsTerminal = false)
    {
        var host = new CommandHost(userLogDirectory, verbose, interactive, stdoutIsTerminal);

        var rootCommand = new RootCommand(Description);
        host.AddGlobalOptions(rootCommand);

        MakeHelpAndVersionHonourJson(rootCommand, host);

        rootCommand.Subcommands.Add(DiscoverCommand.Create(host));
        rootCommand.Subcommands.Add(ScanCommand.Create(host));
        rootCommand.Subcommands.Add(TrackCommand.Create(host));
        rootCommand.Subcommands.Add(UntrackCommand.Create(host));
        rootCommand.Subcommands.Add(ManageCommand.Create(host));
        rootCommand.Subcommands.Add(ReportCommand.Create(host));
        rootCommand.Subcommands.Add(HandoffCommand.Create(host));
        rootCommand.Subcommands.Add(SearchCommand.Create(host));
        rootCommand.Subcommands.Add(DetailsCommand.Create(host));
        rootCommand.Subcommands.Add(TrustCommand.Create(host));
        rootCommand.Subcommands.Add(SkillsCommand.Create(host));

        if (replLauncher is not null)
        {
            rootCommand.SetAction((parseResult, cancellationToken) =>
            {
                if (host.Format(parseResult) == OutputFormat.Text)
                {
                    return replLauncher.LaunchAsync(host.Verbose(parseResult), cancellationToken);
                }

                WriteStatus(parseResult, host, rootCommand);
                return Task.FromResult(ExitCodes.Success);
            });
        }
        else
        {
            rootCommand.SetAction(parseResult =>
            {
                WriteStatus(parseResult, host, rootCommand);
                return ExitCodes.Success;
            });
        }

        return rootCommand;
    }

    /// <summary>
    /// Runs <paramref name="args"/> on <paramref name="root"/>. An exception from a command is reported through
    /// <see cref="FailUnexpected"/> instead of System.CommandLine's stack trace.
    /// </summary>
    internal static async Task<int> InvokeAsync(RootCommand root, string[] args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(root);

        var trackedOutput = new WriteTrackingTextWriter(output);
        ParseResult? parseResult = null;
        try
        {
            parseResult = root.Parse(args, ReplParser.CreateConfiguration());
            return await CommandSpan.InvokeAsync(
                parseResult,
                new InvocationConfiguration
                {
                    Output = trackedOutput,
                    Error = error,
                    EnableDefaultExceptionHandler = false,
                })
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return ExitCodes.GeneralError;
        }
        catch (Exception ex)
        {
            return FailUnexpected(trackedOutput.HasWritten ? null : parseResult, ex, output, error);
        }
    }

    /// <summary>
    /// Reports an exception no command caught. The object goes on stdout only when <paramref name="parseResult"/>
    /// asked for <c>--json</c>; pass <c>null</c> when parsing never finished or stdout already has output.
    /// </summary>
    internal static int FailUnexpected(
        ParseResult? parseResult, Exception exception, TextWriter output, TextWriter error)
    {
        var options = new GlobalOptions();
        var pretty = parseResult?.GetValue<bool>(options.JsonPretty.Name) ?? false;
        var json = pretty || (parseResult?.GetValue<bool>(options.Json.Name) ?? false);
        var context = json ? OutputContext.Json(output, error, pretty) : OutputContext.Text(output, error);
        return context.FailUnexpected(OutputContext.RootCommand, exception);
    }

    /// <summary>The REPL's report of a command that threw: under <c>--json</c>, the object after its line.</summary>
    internal static void ReportReplException(ParseResult parseResult, Exception exception, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(exception);

        _ = FailUnexpected(parseResult, exception, output, TextWriter.Null);
    }

    private static void MakeHelpAndVersionHonourJson(RootCommand rootCommand, CommandHost host)
    {
        foreach (var option in rootCommand.Options)
        {
            switch (option)
            {
                case HelpOption helpOption when helpOption.Action is SynchronousCommandLineAction defaultHelp:
                    helpOption.Action = new JsonAwareHelpAction(defaultHelp, host);
                    break;
                case VersionOption versionOption:
                    versionOption.Action = new JsonAwareVersionAction(host);
                    break;
            }
        }
    }

    private static void WriteStatus(ParseResult parseResult, CommandHost host, RootCommand rootCommand)
    {
        var output = parseResult.InvocationConfiguration.Output;

        if (host.Format(parseResult) == OutputFormat.Json)
        {
            var commands = new JsonArray();
            foreach (var sub in rootCommand.Subcommands)
            {
                commands.Add(new JsonObject
                {
                    ["name"] = sub.Name,
                    ["description"] = sub.Description ?? string.Empty,
                });
            }
            var status = new JsonObject
            {
                ["tool"] = "ody",
                ["status"] = "ready",
                ["commands"] = commands,
            };
            var pretty = host.Pretty(parseResult);
            output.WriteLine(status.ToJsonString(pretty ? PrettyJson : CompactJson));
        }
        else
        {
            output.WriteLine(Description);
            if (rootCommand.Subcommands.Count == 0)
            {
                output.WriteLine("No commands are available yet. Run 'ody --help' for usage.");
            }
            else
            {
                output.WriteLine("Run 'ody --help' for usage. Available commands:");
                foreach (var sub in rootCommand.Subcommands)
                {
                    output.WriteLine($"  {sub.Name,-12} {sub.Description}");
                }
            }
        }
    }
}
