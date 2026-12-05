using Odyssey.ConsoleUi.Repl;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ReplActivityLineTests
{
    private const int Wide = 200;

    [Test]
    public async Task Render_NamesTheCommandAndWholeSecondsElapsed()
    {
        var line = Render("scan", tick: 0, elapsed: TimeSpan.FromMilliseconds(12_400));

        await Assert.That(line).IsEqualTo("⠋ scan… 12s");
    }

    [Test]
    public async Task Render_AdvancesTheGlyphWithTheTick()
    {
        var first = Render("scan", tick: 0, elapsed: TimeSpan.Zero);
        var second = Render("scan", tick: 1, elapsed: TimeSpan.Zero);

        await Assert.That(second).IsNotEqualTo(first);
    }

    [Test]
    public async Task Render_TickWrapsPastTheLastFrame()
    {
        var frameCount = Spinner.Known.Dots.Frames.Count;

        var first = Render("scan", tick: 0, elapsed: TimeSpan.Zero);
        var wrapped = Render("scan", tick: frameCount, elapsed: TimeSpan.Zero);

        await Assert.That(wrapped).IsEqualTo(first);
    }

    [Test]
    public async Task Render_AsciiSpinner_UsesItsOwnFrames()
    {
        var line = ReplActivityLine.Render(Spinner.Known.Line, "scan", tick: 0, elapsed: TimeSpan.Zero, Wide);

        await Assert.That(line).IsEqualTo("- scan… 0s");
    }

    [Test]
    public async Task Render_LineLongerThanTheTerminal_IsClippedToWidth()
    {
        var line = Render("a-very-long-command-name", tick: 0, elapsed: TimeSpan.Zero, width: 10);

        await Assert.That(line.Length).IsEqualTo(10);
        await Assert.That(line).IsEqualTo("⠋ a-very-l");
    }

    [Test]
    public async Task Render_WidthSmallerThanOneCharacter_RendersNothing()
    {
        var line = Render("scan", tick: 0, elapsed: TimeSpan.Zero, width: 0);

        await Assert.That(line).IsEmpty();
    }

    [Test]
    public async Task Render_LabelCarryingControlCharacters_StripsThem()
    {
        var line = Render("sc\u001b[2Jan\n", tick: 0, elapsed: TimeSpan.Zero);

        await Assert.That(line).IsEqualTo("⠋ sc[2Jan… 0s");
    }

    private static string Render(string label, int tick, TimeSpan elapsed, int width = Wide) =>
        ReplActivityLine.Render(Spinner.Known.Dots, label, tick, elapsed, width);
}
