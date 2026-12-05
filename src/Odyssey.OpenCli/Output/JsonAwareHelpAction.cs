using System.CommandLine;
using System.CommandLine.Invocation;
using System.Text.Json.Nodes;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Output;

/// <summary>Wraps the <c>--help</c> action so that under <c>--json</c> it describes the command as JSON.</summary>
internal sealed class JsonAwareHelpAction(
    SynchronousCommandLineAction inner,
    CommandHost host) : SynchronousCommandLineAction
{
    public override int Invoke(ParseResult parseResult)
    {
        if (host.Format(parseResult) != OutputFormat.Json)
        {
            return inner.Invoke(parseResult);
        }

        var command = parseResult.CommandResult.Command;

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

        var pretty = host.Pretty(parseResult);

        parseResult.InvocationConfiguration.Output.WriteLine(
            payload.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));

        return ExitCodes.Success;
    }
}
