using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class InkTests
{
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
    public async Task Fail_OnAColoredStatusLine_WritesTheMessageInTheErrorInk()
    {
        var terminal = new StringWriter { NewLine = "\n" };
        using var error = new StatusLineWriter(terminal, () => 80, Timeout.InfiniteTimeSpan) { Colored = true };

        OutputContext.Text(TextWriter.Null, error).Fail("scan", ExitCodes.GeneralError, "store is locked");

        await Assert.That(terminal.ToString()).IsEqualTo("ody scan: \u001b[31mstore is locked\u001b[0m\n");
    }
}
