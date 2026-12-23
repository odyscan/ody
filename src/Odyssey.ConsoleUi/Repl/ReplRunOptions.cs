using System.CommandLine;
using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>What a host gives <see cref="PrettyPromptReplRunner.RunAsync"/> to run its REPL.</summary>
public sealed class ReplRunOptions
{
    /// <summary>The terminal the prompt, status bar and command output are drawn on.</summary>
    public required IAnsiConsole Console { get; init; }

    /// <summary>The command tree that runs every line that is not a REPL verb.</summary>
    public required RootCommand Root { get; init; }

    /// <summary>The colours of the prompt, the status bar and the <c>help</c> listing.</summary>
    public required ConsoleTheme Theme { get; init; }

    /// <summary>Whether <c>cd</c> is offered.</summary>
    public bool IncludeWorkspaceCommands { get; init; }

    /// <summary>The key hints on the left of the status bar.</summary>
    public required string Hints { get; init; }

    /// <summary>The status bar's right label, read again before each line.</summary>
    public required Func<string> RightLabel { get; init; }

    /// <summary>What the session keeps across lines: the workspace and the history. The REPL updates it.</summary>
    public required ReplSessionState State { get; init; }

    /// <summary>Standard error for each command line and REPL verb.</summary>
    public required TextWriter Error { get; init; }

    /// <summary>Logs what a line's failure prints only as a message, at Information.</summary>
    public required ILogger Logger { get; init; }

    /// <summary>See <see cref="ReplSessionConfig.ParserConfiguration"/>.</summary>
    public ParserConfiguration? ParserConfiguration { get; init; }

    /// <summary>See <see cref="ReplSessionConfig.RenderBanner"/>.</summary>
    public Action<IAnsiConsole>? RenderBanner { get; init; }

    /// <summary>See <see cref="ReplSessionConfig.WorkspaceOption"/>.</summary>
    public Func<Command, Option?>? WorkspaceOption { get; init; }

    /// <summary>See <see cref="ReplSessionConfig.ActivityIndicator"/>.</summary>
    public IReplActivityIndicator? ActivityIndicator { get; init; }

    /// <summary>
    /// The values a command's argument can take right now, by command name, which completion offers before the
    /// command's flags. Asked on each keystroke, so it must be quick.
    /// </summary>
    public Func<string, IReadOnlyList<string>>? ArgumentValues { get; init; }

    /// <summary>See <see cref="ReplSessionConfig.ReportException"/>.</summary>
    public Action<ParseResult, Exception, TextWriter>? ReportException { get; init; }
}
