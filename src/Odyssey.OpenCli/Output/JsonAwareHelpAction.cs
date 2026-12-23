using System.CommandLine;
using System.CommandLine.Invocation;
using System.Text.Json.Nodes;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// Wraps the <c>--help</c> action, which also runs after a parse error. Under <c>--json</c> it describes the command
/// as JSON; in the shell the usage line names the command as it is typed there, without the tool.
/// </summary>
internal sealed class JsonAwareHelpAction(
    SynchronousCommandLineAction inner,
    CommandHost host) : SynchronousCommandLineAction
{
    public override int Invoke(ParseResult parseResult)
    {
        var context = host.CreateContext(parseResult);
        if (context.Format == OutputFormat.Json)
        {
            WriteJson(parseResult.CommandResult.Command, context);
            return ExitCodes.Success;
        }

        return context.Interactive ? InvokeWithoutToolName(parseResult) : inner.Invoke(parseResult);
    }

    private int InvokeWithoutToolName(ParseResult parseResult)
    {
        var configuration = parseResult.InvocationConfiguration;
        var output = configuration.Output;
        using var help = new StringWriter();
        configuration.Output = help;
        try
        {
            return inner.Invoke(parseResult);
        }
        finally
        {
            configuration.Output = output;
            output.Write(WithoutToolName(help.ToString(), parseResult.RootCommandResult.Command.Name));
        }
    }

    /// <summary>
    /// Takes the last line that starts with the tool's name: the description above the usage line can start with it
    /// too. The "Usage:" heading is translated, so it is no landmark.
    /// </summary>
    private static string WithoutToolName(string help, string toolName)
    {
        const string Indent = "  ";
        var usage = help.LastIndexOf($"{Environment.NewLine}{Indent}{toolName} ", StringComparison.Ordinal);
        return usage < 0
            ? help
            : help.Remove(usage + Environment.NewLine.Length + Indent.Length, toolName.Length + 1);
    }

    private static void WriteJson(Command command, OutputContext context)
    {
        var optionsArray = new JsonArray();
        foreach (var option in command.Options)
        {
            optionsArray.Add(new JsonObject
            {
                ["name"] = option.Name,
                ["description"] = option.Description ?? string.Empty,
            });
        }

        var commandsArray = new JsonArray();
        foreach (var subcommand in command.Subcommands)
        {
            commandsArray.Add(new JsonObject
            {
                ["name"] = subcommand.Name,
                ["description"] = subcommand.Description ?? string.Empty,
            });
        }

        var payload = new JsonObject
        {
            ["name"] = command.Name,
            ["description"] = command.Description ?? string.Empty,
            ["options"] = optionsArray,
            ["commands"] = commandsArray,
        };

        context.Out.WriteLine(
            payload.ToJsonString(context.Pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
    }
}
