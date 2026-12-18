using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Logging;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Logging;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Repl;

/// <summary>
/// Runs the REPL on the real console. The workspace starts at the current directory and moves with <c>cd</c>.
/// </summary>
internal sealed class PrettyPromptReplLauncher : IReplLauncher
{
    public async Task<int> LaunchAsync(bool verbose, bool noColor, CancellationToken cancellationToken)
    {
        var console = AnsiConsole.Console;
        var state = new ReplSessionState(Environment.CurrentDirectory);
        var stderr = Console.Error;

        Console.SetError(ReplActivity.WrapWriter(stderr));
        try
        {
            using var log = new RunLog(
                () => RunLogFolder.UserDirectory, $"{OutputContext.RootCommand} repl", verbose, stderr, TimeProvider.System);
            using var loggerFactory = LoggerFactory.Create(logging => logging.AddOpenCliLog(log));
            var options = new ReplRunOptions
            {
                Console = console,
                Root = CliBootstrapper.BuildRootCommand(
                    replLauncher: null, RunLogFolder.UserDirectory, verbose, interactive: true, noColor: noColor),
                Theme = ReplPalette.Theme,
                IncludeWorkspaceCommands = true,
                Hints = "help: ?  ·  exit: Ctrl-D",
                RightLabel = () =>
                {
                    var status = new ReplStatus(ReplBanner.VersionLabel, state.WorkspacePath ?? string.Empty);
                    return $"{ReplBanner.ProductName} {status.Version} · {status.DisplayWorkspace}";
                },
                State = state,
                Error = stderr,
                Logger = loggerFactory.CreateLogger(typeof(ReplSession)),
                ParserConfiguration = ReplParser.CreateConfiguration(),
                RenderBanner = ReplBanner.Render,
                WorkspaceOption = CommandHost.WorkspaceOptionFor,
                ActivityIndicator = new ConsoleReplActivityIndicator(
                    console, loggerFactory.CreateLogger<ConsoleReplActivityIndicator>()),
                ReportException = CliBootstrapper.ReportReplException,
            };
            return await PrettyPromptReplRunner.RunAsync(options, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Console.SetError(stderr);
        }
    }
}
