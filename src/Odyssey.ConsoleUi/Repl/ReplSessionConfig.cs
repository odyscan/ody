using System.CommandLine;
using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>What the host gives a <see cref="ReplSession"/>.</summary>
internal sealed class ReplSessionConfig
{
    /// <summary>The command tree that runs every line that is not a REPL verb.</summary>
    public required RootCommand Root { get; init; }

    /// <summary>The commands <c>help</c> lists.</summary>
    public required CommandRegistry Registry { get; init; }

    /// <summary>The colours of the <c>help</c> listing.</summary>
    public required ConsoleTheme Theme { get; init; }

    /// <summary>Logs what a line's failure prints only as a message, at Information.</summary>
    public required ILogger Logger { get; init; }

    /// <summary>
    /// Parser configuration for every line; <c>null</c> uses the default. See
    /// <see cref="ReplParser.CreateConfiguration"/>.
    /// </summary>
    public ParserConfiguration? ParserConfiguration { get; init; }

    /// <summary>
    /// Returns the option of a command that takes the session workspace, or <c>null</c> when it takes none.
    /// When the line lacks that option, the loop appends it with the workspace path.
    /// </summary>
    public Func<Command, Option?>? WorkspaceOption { get; init; }

    /// <summary>Drawn once, before the first prompt.</summary>
    public Action<IAnsiConsole>? RenderBanner { get; init; }

    /// <summary>
    /// Shows that a command is still running. The loop starts one activity per command and stops it when
    /// the command returns. Hosts that show their own progress leave it unset.
    /// </summary>
    public IReplActivityIndicator? ActivityIndicator { get; init; }

    /// <summary>
    /// Called after a command that threw has printed its <c>Error: &lt;message&gt;</c> line, with the line's parse
    /// result and stdout. <c>null</c> adds nothing.
    /// </summary>
    public Action<ParseResult, Exception, TextWriter>? ReportException { get; init; }
}
