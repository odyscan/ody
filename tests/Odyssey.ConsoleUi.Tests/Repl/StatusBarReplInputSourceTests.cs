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
}
