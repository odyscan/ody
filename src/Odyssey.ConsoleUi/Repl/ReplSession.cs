using System.CommandLine;
using System.Security;
using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Parsing;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// The REPL loop. It runs the verbs in <see cref="ReplBuiltinCommands"/> and
/// <see cref="ReplSessionCommands"/> itself and sends every other line through the host's
/// <see cref="RootCommand"/>. It never touches <see cref="Console"/>, so tests drive it with a fake input.
/// </summary>
public static class ReplSession
{
    private enum Outcome
    {
        Continue,
        Exit,
        Unhandled,
    }

    /// <summary>Runs the loop until the user exits or input ends. Returns <c>0</c> on a clean exit.</summary>
    internal static async Task<int> RunAsync(
        IReplInputSource input,
        ReplSessionContext context,
        CancellationToken cancellationToken)
    {
        ThrowIfIncomplete(input, context);

        context.Config.RenderBanner?.Invoke(context.Console);

        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            var outcome = await RunLineAsync(line.Trim(), context, cancellationToken)
                .ConfigureAwait(false);
            if (outcome == Outcome.Exit)
            {
                return 0;
            }
        }

        return 0;
    }

    private static void ThrowIfIncomplete(IReplInputSource input, ReplSessionContext context)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Console);
        ArgumentNullException.ThrowIfNull(context.Error);
        ArgumentNullException.ThrowIfNull(context.Config);
        ArgumentNullException.ThrowIfNull(context.State);
    }

    /// <summary>Runs one trimmed line: a session verb itself, any other line through the command tree.</summary>
    private static async Task<Outcome> RunLineAsync(
        string trimmed,
        ReplSessionContext context,
        CancellationToken cancellationToken)
    {
        var tokens = ArgTokenizer.Split(trimmed);
        if (tokens.Length == 0)
        {
            return Outcome.Continue;
        }

        var outcome = TryExecuteSessionVerb(tokens, context);
        if (outcome == Outcome.Continue)
        {
            RememberSessionVerb(tokens[0], trimmed, context.State);
        }

        if (outcome != Outcome.Unhandled)
        {
            return outcome;
        }

        var parseResult = ResolveAgainstWorkspace(context, tokens);
        if (parseResult.Errors.Count == 0)
        {
            context.State.History.Add(trimmed);
        }

        await DispatchUnderActivityAsync(parseResult, tokens[0], context, cancellationToken)
            .ConfigureAwait(false);
        return Outcome.Continue;
    }

    private static void RememberSessionVerb(string verb, string line, ReplSessionState state)
    {
        if (!ReplSessionCommands.History.Matches(verb))
        {
            state.History.Add(line);
        }
    }

    private static async Task DispatchUnderActivityAsync(
        ParseResult parseResult,
        string verb,
        ReplSessionContext context,
        CancellationToken cancellationToken)
    {
        var activity = context.Config.ActivityIndicator?.Start(verb);
        ReplActivity.Current = activity;
        try
        {
            await DispatchAsync(
                parseResult,
                context.Config,
                ActivityStoppingTextWriter.Wrap(context.Console.Profile.Out.Writer, activity),
                ActivityStoppingTextWriter.Wrap(context.Error, activity),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            activity?.Stop();
            ReplActivity.Current = null;
        }
    }

    /// <summary>
    /// Runs a parsed line. A command that throws prints one <c>Error: &lt;message&gt;</c> line, plus what
    /// <see cref="ReplSessionConfig.ReportException"/> adds, instead of ending the loop.
    /// </summary>
    private static async Task DispatchAsync(
        ParseResult parseResult,
        ReplSessionConfig config,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var invocation = new InvocationConfiguration
        {
            Output = output,
            Error = error,
            EnableDefaultExceptionHandler = false,
        };

        try
        {
            await CommandSpan.InvokeAsync(parseResult, invocation, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            config.Logger.LogInformation(ex, "A REPL command failed.");
            error.WriteLine($"Error: {ex.Message}");
            config.ReportException?.Invoke(parseResult, ex, output);
        }
    }

    private static Outcome TryExecuteSessionVerb(IReadOnlyList<string> tokens, ReplSessionContext context)
    {
        var verb = tokens[0];

        if (ReplBuiltinCommands.Exit.Matches(verb))
        {
            return Outcome.Exit;
        }

        if (ReplBuiltinCommands.Help.Matches(verb))
        {
            ConsoleHelp.Print(context.Console, context.Config.Theme, context.Config.Registry);
            return Outcome.Continue;
        }

        return TryExecuteStateVerb(tokens, context);
    }

    /// <summary>Runs <c>clear</c>, <c>history</c> or, when there is a workspace, <c>cd</c>.</summary>
    private static Outcome TryExecuteStateVerb(IReadOnlyList<string> tokens, ReplSessionContext context)
    {
        var verb = tokens[0];
        var console = context.Console;
        var state = context.State;

        if (ReplSessionCommands.Clear.Matches(verb))
        {
            console.Clear();
            return Outcome.Continue;
        }

        if (ReplSessionCommands.History.Matches(verb))
        {
            RenderHistory(console, state);
            return Outcome.Continue;
        }

        if (state.HasWorkspace && ReplSessionCommands.ChangeDirectory.Matches(verb))
        {
            ChangeWorkspace(tokens, console, context.Error, context.Config.Logger, state);
            return Outcome.Continue;
        }

        return Outcome.Unhandled;
    }

    private static void RenderHistory(IAnsiConsole console, ReplSessionState state)
    {
        if (state.History.Count == 0)
        {
            console.WriteLine("(no history yet)");
            return;
        }

        for (var i = 0; i < state.History.Count; i++)
        {
            console.WriteLine($"  {i + 1,3}  {state.History[i]}");
        }
    }

    private static void ChangeWorkspace(
        IReadOnlyList<string> tokens,
        IAnsiConsole console,
        TextWriter error,
        ILogger logger,
        ReplSessionState state)
    {
        if (tokens.Count < 2)
        {
            console.WriteLine($"workspace: {state.WorkspacePath}");
            return;
        }

        var target = tokens[1];
        string resolved;
        try
        {
            resolved = Path.GetFullPath(target, state.WorkspacePath!);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException or SecurityException)
        {
            logger.LogInformation(ex, "cd: the target path is not valid.");
            error.WriteLine($"cd: '{target}' is not a valid path: {ex.Message}");
            return;
        }

        if (!Directory.Exists(resolved))
        {
            error.WriteLine($"cd: '{resolved}' does not exist or is not a directory.");
            return;
        }

        state.WorkspacePath = resolved;
        console.WriteLine($"workspace: {resolved}");
    }

    /// <summary>
    /// Parses the line. When the command takes the workspace option and the line lacks it, appends the
    /// session workspace and parses again.
    /// </summary>
    private static ParseResult ResolveAgainstWorkspace(ReplSessionContext context, string[] argv)
    {
        var config = context.Config;
        var state = context.State;
        var parseResult = Parse(config, argv);

        if (!state.HasWorkspace)
        {
            return parseResult;
        }

        var workspaceOption = config.WorkspaceOption?.Invoke(parseResult.CommandResult.Command);
        if (workspaceOption is null || parseResult.GetResult(workspaceOption) is not null)
        {
            return parseResult;
        }

        return Parse(config, [.. argv, workspaceOption.Name, state.WorkspacePath!]);
    }

    private static ParseResult Parse(ReplSessionConfig config, string[] argv) =>
        config.ParserConfiguration is null
            ? config.Root.Parse(argv)
            : config.Root.Parse(argv, config.ParserConfiguration);
}
