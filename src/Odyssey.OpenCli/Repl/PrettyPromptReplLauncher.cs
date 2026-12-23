using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Logging;
using Odyssey.ConsoleUi.Output;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Logging;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Spectre.Console;

namespace Odyssey.OpenCli.Repl;

/// <summary>
/// Runs the REPL on the real console. The workspace starts at the current directory and moves with <c>cd</c>.
/// When <paramref name="error"/> is a <see cref="StatusLineWriter"/>, the running command and its progress share
/// that one line.
/// </summary>
internal sealed class PrettyPromptReplLauncher(TextWriter error) : IReplLauncher
{
    public async Task<int> LaunchAsync(bool verbose, bool noColor, CancellationToken cancellationToken)
    {
        var console = AnsiConsole.Console;
        var state = new ReplSessionState(Environment.CurrentDirectory);
        var consoleError = Console.Error;
        var statusLine = error as StatusLineWriter;

        Console.SetError(error);
        try
        {
            using var log = new RunLog(
                () => RunLogFolder.UserDirectory, $"{OutputContext.RootCommand} repl", verbose, error, TimeProvider.System);
            using var loggerFactory = LoggerFactory.Create(logging => logging.AddOpenCliLog(log));
            var options = new ReplRunOptions
            {
                Console = console,
                Root = CliBootstrapper.BuildRootCommand(
                    replLauncher: null, RunLogFolder.UserDirectory, verbose, interactive: true, noColor: noColor,
                    shellWorkspace: () => state.WorkspacePath),
                Theme = ReplPalette.Theme,
                IncludeWorkspaceCommands = true,
                Hints = "help: ?  ·  exit: Ctrl-D",
                RightLabel = () =>
                {
                    var status = new ReplStatus(ReplBanner.VersionLabel, state.WorkspacePath ?? string.Empty);
                    return $"{ReplBanner.ProductName} {status.Version} · {status.DisplayWorkspace}";
                },
                State = state,
                Error = error,
                Logger = loggerFactory.CreateLogger(typeof(ReplSession)),
                ParserConfiguration = ReplParser.CreateConfiguration(),
                RenderBanner = ReplBanner.Render,
                WorkspaceOption = CommandHost.WorkspaceOptionFor,
                ActivityIndicator = statusLine is null ? null : new StatusLineActivityIndicator(statusLine),
                ArgumentValues = command => ReportIdsFor(command, state.WorkspacePath),
                ReportException = CliBootstrapper.ReportReplException,
            };
            return await PrettyPromptReplRunner.RunAsync(options, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Console.SetError(consoleError);
        }
    }

    internal static IReadOnlyList<string> ReportIdsFor(string command, string? workspacePath) =>
        command == ReportShowCommand.CommandLabel
        && !string.IsNullOrWhiteSpace(workspacePath)
        && ReportPackageIds.TryRead(new OdysseyWorkspace(workspacePath), out var packages)
            ? packages
            : [];
}
