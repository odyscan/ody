using System.Text;
using Odyssey.ConsoleUi.Output;

namespace Odyssey.ConsoleUi.Tests.Output;

public sealed class TerminalTests
{
    [Test]
    [Arguments("utf-8", false, false, true)]
    [Arguments("utf-8", false, true, true)]
    [Arguments("us-ascii", true, false, false)]
    [Arguments("us-ascii", true, true, true)]
    [Arguments("us-ascii", false, true, false)]
    public async Task ShowsUnicode_GoesByTheEncodingTheConsoleStartedWith(
        string startedWith, bool switched, bool onWindows, bool expected)
    {
        var shows = Terminal.ShowsUnicode(Encoding.GetEncoding(startedWith), switched, onWindows);

        await Assert.That(shows).IsEqualTo(expected)
            .Because("a Unix terminal that did not start in UTF-8 may not draw braille, and a Windows console starts on a code page whatever it can draw");
    }
}
