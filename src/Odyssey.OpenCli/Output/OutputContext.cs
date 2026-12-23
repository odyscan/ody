using System.Text.Json.Nodes;
using Odyssey.ConsoleUi.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// Where and how one <c>ody</c> command writes. <paramref name="Color"/>: stdout may use ANSI color, on a terminal
/// or in the REPL. <paramref name="Interactive"/>: the command may prompt, in the REPL only.
/// </summary>
internal sealed record OutputContext(
    TextWriter Out,
    TextWriter Error,
    OutputFormat Format,
    bool Pretty,
    bool Color,
    bool Interactive)
{
    public static OutputContext Text(TextWriter output, TextWriter? error = null) =>
        new(output, error ?? TextWriter.Null, OutputFormat.Text, Pretty: false, Color: false, Interactive: false);

    public static OutputContext Json(TextWriter output, TextWriter? error = null, bool pretty = false) =>
        new(output, error ?? TextWriter.Null, OutputFormat.Json, pretty, Color: false, Interactive: false);

    /// <summary>The <c>--path</c> a command run outside the shell needs to read this workspace; empty when none.</summary>
    public string WorkspacePath { get; init; } = string.Empty;

    /// <summary>The <c>--path</c> a line typed in the shell needs, which adds the shell's own workspace by itself.</summary>
    public string ShellWorkspacePath { get; init; } = string.Empty;

    /// <summary>The <c>command</c> of a failure outside any command, such as an unknown one.</summary>
    public const string RootCommand = "ody";

    /// <summary>Why a suggestion has no command.</summary>
    public const string UnsafePath = "the workspace path is not safe to paste into a shell";

    /// <summary>
    /// The one way a command fails: writes <c>ody &lt;command&gt;: &lt;message&gt;</c> on stderr (no <c>ody</c> in the shell) and, under
    /// <c>--json</c>, the error object on stdout. <paramref name="stderrOnly"/> skips the object, for a step after
    /// which the command still prints its result. Returns <paramref name="exitCode"/>.
    /// </summary>
    public int Fail(string command, int exitCode, string message, bool stderrOnly = false) =>
        WriteFailure(command, exitCode, message, stderrOnly ? null : message);

    /// <summary>
    /// Fails with an exception no command caught. Its message stays on stderr, since it can hold a path or a
    /// secret; the object names only the exception type.
    /// </summary>
    public int FailUnexpected(string command, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var type = exception.GetType().Name;
        return WriteFailure(
            command,
            ExitCodes.GeneralError,
            $"unexpected error: {type}: {exception.Message}",
            $"unexpected error: {type}");
    }

    /// <summary>Under <c>--json</c>, writes the error object alone, for a failure that wrote its own stderr.</summary>
    public void WriteErrorObject(string command, int exitCode, string message)
    {
        if (Format != OutputFormat.Json)
        {
            return;
        }

        var failure = new JsonObject
        {
            ["command"] = command,
            ["error"] = new JsonObject { ["code"] = ExitCodes.ErrorCode(exitCode), ["message"] = message },
        };
        Out.WriteLine(failure.ToJsonString(Pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        Out.Flush();
    }

    private int WriteFailure(string command, int exitCode, string sentence, string? objectMessage)
    {
        Error.WriteLine($"{(command == RootCommand ? RootCommand : StderrInvocation(command))}: {Error.Inked(sentence, Ink.Error)}");
        Error.Flush();
        if (objectMessage is not null)
        {
            WriteErrorObject(command, exitCode, objectMessage);
        }

        return exitCode;
    }

    /// <summary>
    /// <paramref name="command"/> as the reader types it: bare for a person in the shell, after <c>ody</c> elsewhere.
    /// Under <c>--json</c> the reader is a tool, which runs it outside the shell.
    /// </summary>
    public string Invocation(string command) =>
        Interactive && Format == OutputFormat.Text ? command : $"{RootCommand} {command}";

    /// <summary><see cref="Invocation"/> for stderr, which a person reads in the shell even under <c>--json</c>.</summary>
    public string StderrInvocation(string command) => Interactive ? command : $"{RootCommand} {command}";

    /// <summary>
    /// A command to suggest that reads this workspace: <see cref="Invocation"/> with the <c>--path</c> it needs, or null
    /// when that path is not safe to paste.
    /// </summary>
    public string? WorkspaceCommand(string command) =>
        Interactive && Format == OutputFormat.Text ? CommandInShell(command) : WorkspaceCommandOutsideShell(command);

    /// <summary>The same for an agent, which runs it outside the shell.</summary>
    public string? WorkspaceCommandOutsideShell(string command) =>
        WithPath($"{RootCommand} {command}", WorkspacePath, path => path.ToShellArgument(OperatingSystem.IsWindows()));

    /// <summary><see cref="WorkspaceCommand"/> as part of a sentence, which says why when there is no command.</summary>
    public string Suggestion(string command) => WorkspaceCommand(command) ?? InWords(command);

    /// <summary><see cref="Suggestion"/> with the command in quotes.</summary>
    public string QuotedSuggestion(string command) => Quoted(WorkspaceCommand(command), command);

    /// <summary><see cref="QuotedSuggestion"/> for stderr, which a person reads in the shell even under <c>--json</c>.</summary>
    public string QuotedStderrSuggestion(string command) =>
        Quoted(Interactive ? CommandInShell(command) : WorkspaceCommandOutsideShell(command), command);

    /// <summary>What to do, for a <paramref name="command"/> that can't be shown.</summary>
    public static string InWords(string command) => $"{command} on this workspace (no command: {UnsafePath})";

    private static string Quoted(string? line, string command) => line is null ? InWords(command) : $"'{line}'";

    private string? CommandInShell(string command) => WithPath(command, ShellWorkspacePath, path => path.ToOdyShellArgument());

    private static string? WithPath(string command, string path, Func<string, string?> quote) =>
        path.Length == 0 ? command
        : quote(path) is { } argument ? $"{command} --path {argument}"
        : null;

    /// <summary>
    /// Writes a line that holds a command. A Spectre console would break it at the console's width, and a command
    /// broken in two can't be copied.
    /// </summary>
    public void WriteCommandLine(string line, Ink? ink = null)
    {
        var plain = line.WithoutControlCharacters();
        Out.WriteLine(Color && ink is not null ? ink.Ansi(plain) : plain);
    }

    /// <summary><paramref name="markdown"/> styled for a person under <see cref="Color"/>, else as it is for a tool.</summary>
    public string RenderMarkdown(string markdown) => Color ? TerminalMarkdown.Render(markdown) : markdown;

    /// <summary>A Spectre console over <see cref="Out"/>; plain (no ANSI) unless <see cref="Color"/> is on.</summary>
    public IAnsiConsole CreateConsole()
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = Color ? AnsiSupport.Yes : AnsiSupport.No,
            ColorSystem = Color ? ColorSystemSupport.Standard : ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(Out),
        });

        if (Color)
        {
            console.Profile.Width = AnsiConsole.Console.Profile.Width;
        }

        return console;
    }

    /// <summary>A table with these column headers, rounded and coloured under <see cref="Color"/>.</summary>
    public Table NewTable(params string[] headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var table = new Table();
        if (Color)
        {
            table.Border(TableBorder.Rounded).BorderStyle(new Style(decoration: Decoration.Dim));
        }

        foreach (var header in headers)
        {
            table.AddColumn(Heading(header));
        }

        return table;
    }

    public Style StyleFor(Ink? ink) => Ink.StyleFor(ink, Color);

    /// <summary><paramref name="text"/> as it is, in <paramref name="ink"/> under <see cref="Color"/>.</summary>
    public Text Inked(string text, Ink? ink = null) => new(text, StyleFor(ink));

    /// <summary>A column header or grid label, escaped for Spectre markup, bold under <see cref="Color"/>.</summary>
    public string Heading(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var escaped = Markup.Escape(text);
        return Color ? $"[bold]{escaped}[/]" : escaped;
    }
}
