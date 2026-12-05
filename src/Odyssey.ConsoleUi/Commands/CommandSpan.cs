using System.CommandLine;
using System.CommandLine.Parsing;
using System.Diagnostics;

namespace Odyssey.ConsoleUi.Commands;

/// <summary>Invokes a parsed command inside one span, so the spans a command produces share a parent.</summary>
/// <remarks>
/// The span never carries what the user typed: arguments can hold secrets and an exception message can
/// hold a path.
/// </remarks>
public static class CommandSpan
{
    public const string ExitCodeTag = "odyssey.cli.exit_code";
    public const string CancelledTag = "odyssey.cli.cancelled";
    public const string ErrorTypeTag = "error.type";
    internal const string UnknownCommandName = "unknown";

    public static async Task<int> InvokeAsync(
        ParseResult parseResult,
        InvocationConfiguration? configuration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        using var span = SpanNameOf(parseResult) is { } name ? ConsoleUiTelemetry.Source.StartActivity(name) : null;
        try
        {
            var exitCode = await parseResult.InvokeAsync(configuration, cancellationToken).ConfigureAwait(false);
            span?.SetTag(ExitCodeTag, exitCode);
            if (exitCode != 0)
            {
                span?.SetStatus(ActivityStatusCode.Error);
            }

            return exitCode;
        }
        catch (OperationCanceledException)
        {
            span?.SetTag(CancelledTag, true);
            throw;
        }
        catch (Exception ex)
        {
            span?.SetTag(ErrorTypeTag, ex.GetType().Name);
            span?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    /// <summary>
    /// Names the span from the command definitions, never from the typed tokens. A token the parser could
    /// not place is a typo, even under a real group. A bare root launches the REPL or prints status, so it
    /// gets no span.
    /// </summary>
    private static string? SpanNameOf(ParseResult parseResult)
    {
        if (parseResult.UnmatchedTokens.Count > 0)
        {
            return UnknownCommandName;
        }

        var name = string.Empty;
        for (SymbolResult? result = parseResult.CommandResult; result is not null; result = result.Parent)
        {
            if (result is CommandResult { Command: not RootCommand } commandResult)
            {
                name = name.Length == 0 ? commandResult.Command.Name : $"{commandResult.Command.Name} {name}";
            }
        }

        return name.Length > 0 ? name : parseResult.Errors.Count > 0 ? UnknownCommandName : null;
    }
}
