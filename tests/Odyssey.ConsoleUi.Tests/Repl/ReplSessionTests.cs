using System.CommandLine;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Repl;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ReplSessionTests
{
    [Test]
    public async Task Run_ExitCommand_RendersBannerThenReturnsZero()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("exit");

        var exitCode = await RunAsync(console, input, new StringWriter(),
            renderBanner: c => c.WriteLine("BANNER"));

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(writer.ToString()).Contains("BANNER");
        await Assert.That(input.ReadCount).IsEqualTo(1);
    }

    [Test]
    public async Task Run_QuitAlias_AlsoExits()
    {
        var (console, _) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("quit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(input.ReadCount).IsEqualTo(1);
    }

    [Test]
    public async Task Run_EmptyLines_KeepPromptingUntilExit()
    {
        var (console, _) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("", "   ", "exit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(input.ReadCount).IsEqualTo(3);
    }

    [Test]
    public async Task Run_EndOfInput_ExitsCleanly()
    {
        var (console, _) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource();

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(input.ReadCount).IsEqualTo(1);
    }

    [Test]
    public async Task Run_HelpCommand_ListsEveryCommandViaConsoleHelp()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("help", "exit");

        await RunAsync(console, input, new StringWriter());

        var output = writer.ToString();
        await Assert.That(output).Contains("greet");
        await Assert.That(output).Contains("echo");
        await Assert.That(output).Contains("report show");
        await Assert.That(output).Contains("scan");
    }

    [Test]
    public async Task Run_QuestionMark_AlsoRendersHelp()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("?", "exit");

        await RunAsync(console, input, new StringWriter());

        await Assert.That(writer.ToString()).Contains("greet");
    }

    [Test]
    public async Task Run_KnownCommand_IsDispatchedToTheTree()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("greet", "exit");

        await RunAsync(console, input, new StringWriter());

        await Assert.That(writer.ToString()).Contains("hello");
    }

    [Test]
    public async Task Run_UnknownCommand_WritesErrorAndKeepsLooping()
    {
        var (console, _) = SyntheticCli.RecordingAnsi();
        var error = new StringWriter();
        var input = new FakeReplInputSource("frobnicate", "exit");

        var exitCode = await RunAsync(console, input, error);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(error.ToString()).Contains("frobnicate");
        await Assert.That(input.ReadCount).IsEqualTo(2);
    }

    [Test]
    public async Task Run_HistoryCommand_ListsPreviouslyEnteredLines()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("greet", "history", "exit");

        await RunAsync(console, input, new StringWriter());

        await Assert.That(writer.ToString()).Contains("greet").Because("greet was recorded; the history verb itself is not");
    }

    [Test]
    public async Task Run_EverySessionVerb_IsHandledNotDispatchedAsUnknown()
    {
        var root = SyntheticCli.BuildRoot();
        var registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: true);

        var verbs = ReplBuiltinCommands.All
            .Concat(ReplSessionCommands.Common)
            .Append(ReplSessionCommands.ChangeDirectory)
            .SelectMany(c => new[] { c.Name }.Concat(c.Aliases))
            .Where(name => name != "exit" && name != "quit");

        foreach (var verb in verbs)
        {
            var (console, _) = SyntheticCli.RecordingAnsi();
            var error = new StringWriter();
            var input = new FakeReplInputSource(verb, "exit");
            var state = new ReplSessionState(AppContext.BaseDirectory);

            await ReplSession.RunAsync(input, new ReplSessionContext(console, error,
                new ReplSessionConfig { Root = root, Registry = registry, Theme = Sample.Theme, Logger = NullLogger.Instance },
                state), CancellationToken.None);

            await Assert.That(error.ToString()).DoesNotContain(verb);
        }
    }

    [Test]
    public async Task Run_WithWorkspace_ForwardsWorkspaceAsPathToCommandsThatOmitIt()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var workspace = Path.Combine(Path.GetTempPath(), "odyssey-ws-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        try
        {
            var input = new FakeReplInputSource("echo", "exit");
            await RunAsync(console, input, new StringWriter(), state: new ReplSessionState(workspace));

            await Assert.That(writer.ToString()).Contains($"path={workspace}");
        }
        finally
        {
            Directory.Delete(workspace);
        }
    }

    [Test]
    public async Task Run_WithoutWorkspace_DoesNotForwardPath()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource("echo", "exit");

        await RunAsync(console, input, new StringWriter(), state: new ReplSessionState());

        var lines = writer.ToString().Split('\n').Select(l => l.Trim());
        await Assert.That(lines).Contains("path=").Because("a session with no workspace runs echo with no --path value, so the line is empty");
    }

    [Test]
    public async Task Run_CdThenCommand_UsesTheSwitchedWorkspace()
    {
        var first = Path.Combine(Path.GetTempPath(), "odyssey-ws-" + Guid.NewGuid().ToString("N"));
        var second = Path.Combine(Path.GetTempPath(), "odyssey-ws-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        try
        {
            var (console, writer) = SyntheticCli.RecordingAnsi();
            var input = new FakeReplInputSource($"cd {second}", "echo", "exit");

            await RunAsync(console, input, new StringWriter(), state: new ReplSessionState(first));

            await Assert.That(writer.ToString()).Contains($"path={second}");
        }
        finally
        {
            Directory.Delete(first);
            Directory.Delete(second);
        }
    }

    [Test]
    public async Task Run_CdToADirectory_PrintsNothing()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var input = new FakeReplInputSource($"cd {Path.GetTempPath()}", "exit");

        await RunAsync(console, input, new StringWriter());

        await Assert.That(writer.ToString()).IsEmpty()
            .Because("the status bar under the command already shows the new workspace");
    }

    [Test]
    public async Task Run_BareCd_PrintsTheWorkspace()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();

        await RunAsync(console, new FakeReplInputSource("cd", "exit"), new StringWriter());

        await Assert.That(writer.ToString()).Contains($"workspace: {AppContext.BaseDirectory}");
    }

    [Test]
    public async Task Run_UnknownCommand_IsNotRecordedInHistory()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var error = new StringWriter();
        var input = new FakeReplInputSource("frobnicate", "greet", "history", "exit");

        await RunAsync(console, input, error);

        await Assert.That(error.ToString()).Contains("frobnicate");
        var output = writer.ToString();
        await Assert.That(output).Contains("greet");
        await Assert.That(output).DoesNotContain("frobnicate");
    }

    [Test]
    public async Task Run_CommandThatThrows_LogsTheExceptionAtInformation()
    {
        var (console, _) = SyntheticCli.RecordingAnsi();
        var logger = new CapturingLogger();

        await RunAsync(console, new FakeReplInputSource("boom", "exit"), new StringWriter(), logger: logger);

        var entry = logger.Entries.Single(e => e.Exception is not null);
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Information).Because("the Error: line is the user's; the log, at Information, carries the exception to --verbose and export");
        await Assert.That(entry.Exception!.Message).IsEqualTo("kaboom");
    }

    [Test]
    public async Task Run_CommandThatThrows_WritesErrorLineAndKeepsLooping()
    {
        var (console, _) = SyntheticCli.RecordingAnsi();
        var error = new StringWriter();
        var input = new FakeReplInputSource("boom", "exit");

        var exitCode = await RunAsync(console, input, error);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(error.ToString()).Contains("Error: kaboom");
        await Assert.That(input.ReadCount).IsEqualTo(2).Because("the loop survived the throw and read the trailing exit");
    }

    [Test]
    public async Task Run_AtPrefixedValueWhenResponseFilesDisabled_IsTakenLiterally()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var root = SyntheticCli.BuildRoot();
        var config = new ReplSessionConfig
        {
            Root = root,
            Registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: false),
            Theme = Sample.Theme,
            Logger = NullLogger.Instance,
            ParserConfiguration = ReplParser.CreateConfiguration(),
        };
        var input = new FakeReplInputSource("echo --path @notafile", "exit");

        await ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, new StringWriter(), config, new ReplSessionState()),
            CancellationToken.None);

        await Assert.That(writer.ToString()).Contains("path=@notafile");
    }

    [Test]
    public async Task Run_WithWorkspaceLookup_ForwardsWorkspaceToTheOptionItReturns()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var workspace = Path.Combine(Path.GetTempPath(), "odyssey-ws-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        try
        {
            var root = SyntheticCli.BuildRoot();
            var config = new ReplSessionConfig
            {
                Root = root,
                Registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: true),
                Theme = Sample.Theme,
                Logger = NullLogger.Instance,
                WorkspaceOption = command => OptionNamed(command, "--root"),
            };
            var input = new FakeReplInputSource("build", "exit");

            await ReplSession.RunAsync(
                input,
                new ReplSessionContext(console, new StringWriter(), config, new ReplSessionState(workspace)),
                CancellationToken.None);

            await Assert.That(writer.ToString()).Contains($"root={workspace}");
        }
        finally
        {
            Directory.Delete(workspace);
        }
    }

    [Test]
    public async Task Run_WithoutWorkspaceLookup_DoesNotForwardTheWorkspace()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var root = SyntheticCli.BuildRoot();
        var config = new ReplSessionConfig
        {
            Root = root,
            Registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: true),
            Theme = Sample.Theme,
            Logger = NullLogger.Instance,
        };
        var input = new FakeReplInputSource("echo", "exit");

        await ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, new StringWriter(), config, new ReplSessionState(AppContext.BaseDirectory)),
            CancellationToken.None);

        var lines = writer.ToString().Split('\n').Select(l => l.Trim());
        await Assert.That(lines).Contains("path=");
    }

    private static Task<int> RunAsync(
        IAnsiConsole console,
        FakeReplInputSource input,
        TextWriter error,
        Action<IAnsiConsole>? renderBanner = null,
        ReplSessionState? state = null,
        ILogger? logger = null)
    {
        var root = SyntheticCli.BuildRoot();
        var config = new ReplSessionConfig
        {
            Root = root,
            Registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: true),
            Theme = Sample.Theme,
            Logger = logger ?? NullLogger.Instance,
            RenderBanner = renderBanner,
            WorkspaceOption = command => OptionNamed(command, "--path"),
        };
        return ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, error, config, state ?? new ReplSessionState(AppContext.BaseDirectory)),
            CancellationToken.None);
    }

    private static Option? OptionNamed(Command command, string name) =>
        command.Options.FirstOrDefault(option => option.Name == name);
}
