using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Theming;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ReplStatusBarTests
{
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
