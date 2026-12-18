using Odyssey.ConsoleUi.Output;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Output;

public sealed class InkTests
{
    [Test]
    public async Task Style_RendersTheSameCodesAsAnsi()
    {
        Ink[] inks = [Ink.Critical, Ink.Warning, Ink.Error, Ink.Good, Ink.Dim];
        var stdout = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.Standard,
            Out = new AnsiConsoleOutput(stdout),
        });

        foreach (var ink in inks)
        {
            console.Write("word", ink.Style);
        }

        await Assert.That(stdout.ToString()).IsEqualTo(string.Concat(inks.Select(ink => ink.Ansi("word"))))
            .Because("stdout and stderr must show a meaning in the same color");
    }

    [Test]
    public async Task Inked_OnAColoredStatusLine_WrapsTheText()
    {
        using var error = new StatusLineWriter(TextWriter.Null, () => 80, Timeout.InfiniteTimeSpan) { Colored = true };

        await Assert.That(error.Inked("done", Ink.Good)).IsEqualTo("\u001b[32mdone\u001b[0m");
    }

    [Test]
    public async Task Inked_OnAStatusLineWithColorOff_LeavesTheTextAlone()
    {
        using var error = new StatusLineWriter(TextWriter.Null, () => 80, Timeout.InfiniteTimeSpan);

        await Assert.That(error.Inked("done", Ink.Good)).IsEqualTo("done");
    }

    [Test]
    public async Task Inked_OnAPipe_LeavesTheTextAlone()
    {
        await Assert.That(new StringWriter().Inked("done", Ink.Good)).IsEqualTo("done")
            .Because("tools read the piped lines, so their bytes must not change");
    }
}
