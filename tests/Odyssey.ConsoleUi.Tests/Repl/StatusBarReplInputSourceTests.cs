using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Repl;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class StatusBarReplInputSourceTests
{
    [Test]
    public async Task ReadLineAsync_WhenTokenAlreadyCancelled_ReturnsNullWithoutTouchingConsole()
    {
        var prompt = new ReplPrompt(new CommandRegistry(), Sample.Theme);
        await using var source = new StatusBarReplInputSource(
            prompt, AnsiConsole.Console, Sample.Theme, hints: "help", rightLabel: () => "Odyssey v1.0.0");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var result = await source.ReadLineAsync(cts.Token);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task ReadLineAsync_OnceTheLineIsSubmitted_ErasesTheBarAboveIt()
    {
        var (console, writer) = SyntheticCli.RecordingAnsi();
        var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: new FakePromptConsole().Type("scan").Enter());
        await using var source = new StatusBarReplInputSource(prompt, console, Sample.Theme, hints: "help", rightLabel: () => "ody");

        var line = await source.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("scan");
        await Assert.That(writer.ToString()).EndsWith("\u001b[4A\u001b[3M\u001b[1B\r")
            .Because("a bar left above every command fills the scrollback with bars");
    }

    [Test]
    public async Task ReadLineAsync_ConsoleWithoutAnsi_WritesNoEraseCodes()
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Capabilities.Ansi = false;
        var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: new FakePromptConsole().Type("scan").Enter());
        await using var source = new StatusBarReplInputSource(prompt, console, Sample.Theme, hints: "help", rightLabel: () => "ody");

        await source.ReadLineAsync(CancellationToken.None);

        await Assert.That(writer.ToString()).DoesNotContain("\u001b[3M")
            .Because("a terminal that takes no codes would print them as text");
    }
}
