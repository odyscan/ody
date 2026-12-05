using System.CommandLine;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// Runs before the command line's main action whenever <c>--json</c> or <c>--json-pretty</c> is given. On a parse
/// error it prints the error object and turns off the help and typo hints, which would land on stdout; the errors
/// still go to stderr. Both flags share one instance, which handles each parse result once.
/// </summary>
internal sealed class JsonAwareParseErrorAction(CommandHost host) : SynchronousCommandLineAction
{
    private ParseResult? _handled;

    public override bool Terminating => false;

    public override int Invoke(ParseResult parseResult)
    {
        if (parseResult.Errors.Count == 0
            || parseResult.Action is not ParseErrorAction parseError
            || host.Format(parseResult) != OutputFormat.Json
            || ReferenceEquals(_handled, parseResult))
        {
            return ExitCodes.Success;
        }

        _handled = parseResult;
        parseError.ShowHelp = false;
        parseError.ShowTypoCorrections = false;
        OutputContext.Json(parseResult.InvocationConfiguration.Output, pretty: host.Pretty(parseResult))
            .WriteErrorObject(
                CommandPath(parseResult.CommandResult),
                ExitCodes.InvalidUsage,
                string.Join('\n', parseResult.Errors.Select(e => e.Message)));
        return ExitCodes.Success;
    }

    private static string CommandPath(CommandResult command)
    {
        var names = new List<string>();
        for (var result = command; result.Command is not RootCommand; result = (CommandResult)result.Parent!)
        {
            names.Insert(0, result.Command.Name);
        }

        return names.Count == 0 ? OutputContext.RootCommand : string.Join(' ', names);
    }
}
