using System.CommandLine;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Repl;
using Spectre.Console;

namespace Odyssey.OpenCli.Tests.Repl;

/// <summary>
/// A plain-text console over one <see cref="StringWriter"/> that also captures command output, and the
/// <see cref="ReplSessionConfig"/> built from the real command tree.
/// </summary>
internal static class ReplTestHarness
{
    public static (IAnsiConsole Console, StringWriter Writer) CreateConsole()
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
        });
        return (console, writer);
    }

    /// <summary>The session config the real launcher builds: same registry, parser and palette.</summary>
    public static ReplSessionConfig Config(
        RootCommand root,
        Action<IAnsiConsole>? renderBanner = null,
        Action<ParseResult, Exception, TextWriter>? reportException = null) =>
        new()
        {
            Root = root,
            Registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: true),
            Theme = ReplPalette.Theme,
            Logger = NullLogger.Instance,
            ParserConfiguration = ReplParser.CreateConfiguration(),
            RenderBanner = renderBanner,
            WorkspaceOption = CommandHost.WorkspaceOptionFor,
            ReportException = reportException,
        };
}
