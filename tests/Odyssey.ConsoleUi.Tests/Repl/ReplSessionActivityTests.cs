using System.CommandLine;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.ConsoleUi.Output;
using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Tests.Commands;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ReplSessionActivityTests
{
    [Test]
    public async Task Run_DispatchedCommand_StartsActivityThenStopsItBeforeTheFirstByte()
    {
        var events = new List<string>();

        await RunAsync(events, new FakeReplInputSource("scan", "exit"));

        await Assert.That(events).IsEquivalentTo(new List<string> { "start:scan", "stop", "output" });
    }

    [Test]
    public async Task Run_SessionVerb_NeverStartsAnActivity()
    {
        var events = new List<string>();

        await RunAsync(events, new FakeReplInputSource("help", "history", "exit"));

        await Assert.That(events.Any(e => e.StartsWith("start:", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Run_ThrowingCommand_StillStopsTheActivity()
    {
        var events = new List<string>();

        await RunAsync(events, new FakeReplInputSource("boom", "exit"));

        await Assert.That(events).Contains("stop");
    }

    [Test]
    public async Task Run_CommandStoppingTheAmbientActivity_StopsItBeforeAnyOutput()
    {
        var events = new List<string>();
        var root = new RootCommand("Ambient test CLI.");
        var takeover = new Command("takeover", "Stop the ambient activity, as an interactive prompt does.");
        takeover.SetAction(_ =>
        {
            ReplActivity.StopCurrent();
            return 0;
        });
        root.Subcommands.Add(takeover);

        await RunAsync(events, new FakeReplInputSource("takeover", "exit"), root);

        await Assert.That(events).IsEquivalentTo(new List<string> { "start:takeover", "stop" }).Because("the command wrote nothing, so only the ambient stop could have produced this");
    }

    [Test]
    public async Task Run_CancelledCommand_StillStopsTheActivity()
    {
        var events = new List<string>();
        var root = new RootCommand("Cancellation test CLI.");
        var cancel = new Command("cancel", "Throw what a cancelled command throws.");
        cancel.SetAction((Func<ParseResult, int>)(_ => throw new OperationCanceledException()));
        root.Subcommands.Add(cancel);

        await RunAsync(events, new FakeReplInputSource("cancel", "exit"), root);

        await Assert.That(events).IsEquivalentTo(new List<string> { "start:cancel", "stop" })
            .Because("cancellation writes nothing, so only the stop can take the line off");
    }

    [Test]
    public async Task Run_WithAStatusLineForStderr_HandsItToTheCommandAsIs()
    {
        using var status = new StatusLineWriter(new StringWriter(), () => 80, Timeout.InfiniteTimeSpan);
        TextWriter? seen = null;
        var root = new RootCommand("Status line test CLI.");
        var progress = new Command("progress", "Report progress, as scan does.");
        progress.SetAction(parseResult =>
        {
            seen = parseResult.InvocationConfiguration.Error;
            return 0;
        });
        root.Subcommands.Add(progress);

        await RunAsync([], new FakeReplInputSource("progress", "exit"), root, status);

        await Assert.That(seen).IsSameReferenceAs(status)
            .Because("a command keeps its progress on one line only when it is handed the status line itself");
    }

    [Test]
    public async Task Run_DispatchedCommand_RunsInsideACommandSpan()
    {
        using var spans = new RecordedSpans();

        await RunAsync([], new FakeReplInputSource("scan", "exit"));

        await Assert.That(spans.Names).IsEquivalentTo(new List<string> { "scan" });
    }

    private static Task<int> RunAsync(List<string> events, FakeReplInputSource input, RootCommand? root = null, TextWriter? error = null)
    {
        var inner = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(new FakeReplActivityIndicator.LoggingWriter(events, inner)),
        });
        console.Profile.Width = 200;

        root ??= SyntheticCli.BuildRoot();
        var config = new ReplSessionConfig
        {
            Root = root,
            Registry = CommandRegistryFactory.Create(root, includeWorkspaceCommands: false),
            Theme = Sample.Theme,
            Logger = NullLogger.Instance,
            ActivityIndicator = new FakeReplActivityIndicator(events),
        };

        return ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, error ?? new StringWriter(), config, new ReplSessionState()),
            CancellationToken.None);
    }
}
