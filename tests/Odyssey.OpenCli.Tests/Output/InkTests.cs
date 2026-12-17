using Odyssey.OpenCli.Output;
using Odyssey.Reporting.Models;
using Spectre.Console;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class InkTests
{
    [Test]
    public async Task Mark_RendersTheSameCodesAsAnsi()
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
            console.Markup(ink.Mark("word"));
        }

        await Assert.That(stdout.ToString()).IsEqualTo(string.Concat(inks.Select(ink => ink.Ansi("word"))))
            .Because("stdout and stderr must show a meaning in the same color");
    }

    [Test]
    [Arguments(Severity.Critical, "\u001b[1;31mCritical\u001b[0m")]
    [Arguments(Severity.High, "\u001b[33mHigh\u001b[0m")]
    [Arguments(Severity.Low, "\u001b[2mLow\u001b[0m")]
    public async Task For_Severity_IsItsInk(Severity severity, string expected)
    {
        await Assert.That(Ink.For(severity)!.Ansi(severity.ToString())).IsEqualTo(expected);
    }

    [Test]
    public async Task For_Medium_HasNoInk()
    {
        await Assert.That(Ink.For(Severity.Medium)).IsNull();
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

    [Test]
    [Arguments(false, false, null, true)]
    [Arguments(false, false, "", true)]
    [Arguments(true, false, null, false)]
    [Arguments(false, true, null, false)]
    [Arguments(false, false, "1", false)]
    public async Task ColorAllowed_IsOffUnderJsonNoColorFlagOrNoColorVariable(
        bool json, bool noColorFlag, string? noColorVariable, bool expected)
    {
        await Assert.That(Terminal.ColorAllowed(json, noColorFlag, noColorVariable)).IsEqualTo(expected);
    }

    [Test]
    public async Task Fail_OnAColoredStatusLine_WritesTheMessageInTheErrorInk()
    {
        var terminal = new StringWriter { NewLine = "\n" };
        using var error = new StatusLineWriter(terminal, () => 80, Timeout.InfiniteTimeSpan) { Colored = true };

        OutputContext.Text(TextWriter.Null, error).Fail("scan", ExitCodes.GeneralError, "store is locked");

        await Assert.That(terminal.ToString()).IsEqualTo("ody scan: \u001b[31mstore is locked\u001b[0m\n");
    }
}
