using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Repl;
using Spectre.Console;

namespace Odyssey.OpenCli.Tests.Repl;

/// <summary>Drives <see cref="ReplSession"/> against the real command tree.</summary>
public sealed class ReplLoopTests
{
    [Test]
    public async Task Repl_ExitCommand_RendersBannerThenReturnsZero()
    {
        var (console, writer) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource("exit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(writer.ToString()).Contains("▐")
            .Because("a logo glyph shows the banner rendered before the first prompt");
        await Assert.That(input.ReadCount).IsEqualTo(1);
    }

    [Test]
    public async Task Repl_QuitAlias_AlsoExits()
    {
        var (console, _) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource("quit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(input.ReadCount).IsEqualTo(1);
    }

    [Test]
    public async Task Repl_EmptyLines_KeepPromptingUntilExit()
    {
        var (console, _) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource("", "   ", "exit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(input.ReadCount).IsEqualTo(3);
    }

    [Test]
    public async Task Repl_EndOfInput_ExitsCleanly()
    {
        var (console, _) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource();

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(input.ReadCount).IsEqualTo(1).Because("with no lines the first read returns null, as on Ctrl-D");
    }

    [Test]
    public async Task Repl_HelpCommand_ListsEverySubcommand()
    {
        var (console, writer) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource("help", "exit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        var output = writer.ToString();
        await Assert.That(output).Contains("discover");
        await Assert.That(output).Contains("scan");
        await Assert.That(output).Contains("report");
        await Assert.That(output).Contains("search");
        await Assert.That(output).Contains("details");
    }

    [Test]
    public async Task Repl_UnknownCommand_WritesErrorAndKeepsLooping()
    {
        var (console, _) = ReplTestHarness.CreateConsole();
        var error = new StringWriter();
        var input = new FakeReplInputSource("frobnicate", "exit");

        var exitCode = await RunAsync(console, input, error);

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(error.ToString()).Contains("frobnicate");
        await Assert.That(input.ReadCount).IsEqualTo(2).Because("the loop kept going and read the trailing 'exit'");
    }

    [Test]
    public async Task Repl_HistoryCommand_ListsPreviouslyEnteredLines()
    {
        var (console, writer) = ReplTestHarness.CreateConsole();
        const string offlineCommand = "discover --help";
        var input = new FakeReplInputSource("help", offlineCommand, "history", "exit");

        var exitCode = await RunAsync(console, input, new StringWriter());

        await Assert.That(exitCode).IsEqualTo(0);
        var output = writer.ToString();
        await Assert.That(output).Contains(offlineCommand);
        await Assert.That(output).Contains("help");
    }

    private static Task<int> RunAsync(
        IAnsiConsole console,
        FakeReplInputSource input,
        TextWriter error)
    {
        var root = CliBootstrapper.BuildRootCommand(TestLogFolder.Path);
        var state = new ReplSessionState(Environment.CurrentDirectory);
        return ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, error, ReplTestHarness.Config(root, ReplBanner.Render), state),
            CancellationToken.None);
    }
}
