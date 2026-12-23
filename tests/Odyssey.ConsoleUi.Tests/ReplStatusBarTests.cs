using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Theming;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ReplStatusBarTests
{
    [Test]
    [Arguments("cd ..", 80, 1)]
    [Arguments("", 80, 1)]
    [Arguments("rep\nshow", 80, 2)]
    [Arguments("rep\r\nshow", 80, 2)]
    [Arguments("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", 40, 1)]
    [Arguments("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", 40, 2)]
    [Arguments("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", 40, 2)]
    public async Task EraseAbove_RemovesTheBarAndKeepsTheSubmittedLine(string submitted, int width, int promptRows)
    {
        var erase = ReplStatusBar.EraseAbove(submitted, promptWidth: 2, drawnWidth: width, (width, 30));

        await Assert.That(erase).IsEqualTo($"\u001b[{promptRows + 3}A\u001b[3M\u001b[{promptRows}B\r")
            .Because("the prompt wraps two columns early and takes one more row when the line ends a full row");
    }

    [Test]
    [Arguments(80, 100, 30)]
    [Arguments(20, 20, 30)]
    [Arguments(80, 80, 4)]
    public async Task EraseAbove_WhenTheBarMayNotBeWhereItWasDrawn_ErasesNothing(int drawnWidth, int width, int height)
    {
        var erase = ReplStatusBar.EraseAbove("scan", promptWidth: 2, drawnWidth, (width, height));

        await Assert.That(erase).IsEmpty()
            .Because("after a resize, under the bar's smallest width or scrolled off the top, deleting rows would delete output");
    }

    [Test]
    public async Task BuildStatusSegments_BothFit_PadsBetween()
    {
        var (left, right, pad) = ReplStatusBar.BuildStatusSegments("ab", "cd", 20);

        await Assert.That(left).IsEqualTo("ab");
        await Assert.That(right).IsEqualTo("cd");
        await Assert.That(pad).IsEqualTo(14).Because("usable is 18 and each side is 2 wide, so pad is 14");
    }

    [Test]
    public async Task BuildStatusSegments_RightOverflows_TruncatesRight()
    {
        var (left, right, pad) = ReplStatusBar.BuildStatusSegments("hints", new string('x', 100), 20);

        await Assert.That(left).IsEqualTo("hints");
        await Assert.That(right.EndsWith('…')).IsTrue();
        await Assert.That(pad).IsEqualTo(1);
    }

    [Test]
    public async Task BuildStatusSegments_LeftFillsLine_DropsRight()
    {
        var (left, right, pad) = ReplStatusBar.BuildStatusSegments(new string('h', 100), "ignored", 20);

        await Assert.That(left.EndsWith('…')).IsTrue();
        await Assert.That(right).IsEqualTo(string.Empty);
        await Assert.That(pad).IsEqualTo(0);
    }

    [Test]
    public async Task BuildStatusSegments_WideCharRightLabel_StaysWithinTerminalWidth()
    {
        var (left, right, pad) = ReplStatusBar.BuildStatusSegments("help: ?", "C:/中文项目/odyssey", 30);

        var renderedColumns = 1 + ConsoleText.DisplayWidth(left) + pad + ConsoleText.DisplayWidth(right);
        await Assert.That(renderedColumns).IsLessThanOrEqualTo(29).Because("each CJK glyph is two columns, so a layout by string length would overflow; width 30 less the trailing margin is 29");
    }

    [Test]
    public async Task Render_WritesRulesHintsAndLabel()
    {
        var (console, writer) = Sample.Recording();

        ReplStatusBar.Render(console, Sample.Theme, "help: ?", "Odyssey 9.9.9 · /tmp/project");

        var output = writer.ToString();
        await Assert.That(output).Contains("─");
        await Assert.That(output).Contains("help: ?");
        await Assert.That(output).Contains("Odyssey 9.9.9");
        await Assert.That(output).Contains("/tmp/project");
    }
}
