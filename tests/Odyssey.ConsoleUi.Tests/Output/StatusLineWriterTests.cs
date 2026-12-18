using System.Text;
using Odyssey.ConsoleUi.Output;

namespace Odyssey.ConsoleUi.Tests.Output;

public sealed class StatusLineWriterTests
{
    private const string Erase = "\r\u001b[2K";
    private const string EraseToEnd = "\u001b[K";

    private readonly StringWriter _terminal = new() { NewLine = "\n" };

    [Test]
    public async Task Status_DrawsAtOnceAndANewerStatusAtTheNextTick()
    {
        using var writer = Writer();

        writer.Status("ody scan: [1/2] npm a");
        writer.Status("ody scan: [2/2] npm b");
        var beforeTick = _terminal.ToString();
        writer.Tick();

        await Assert.That(beforeTick).IsEqualTo($"\r- ody scan: [1/2] npm a{EraseToEnd}")
            .Because("lookups run several at once, and drawing each one would flicker");
        await Assert.That(_terminal.ToString()).EndsWith($"\r\\ ody scan: [2/2] npm b{EraseToEnd}");
    }

    [Test]
    public async Task Status_WhenColored_IsDrawnDim()
    {
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Colored = true };

        writer.Status("ody scan: checking advisories");

        await Assert.That(_terminal.ToString())
            .IsEqualTo($"\r\u001b[2m- ody scan: checking advisories\u001b[0m{EraseToEnd}");
    }

    [Test]
    public async Task Tick_TurnsTheSpinnerOnTheSameLine()
    {
        using var writer = Writer();
        writer.Status("ody scan: checking advisories");

        writer.Tick();
        writer.Tick();
        writer.Tick();

        await Assert.That(_terminal.ToString()).EndsWith($"\r/ ody scan: checking advisories{EraseToEnd}");
    }

    [Test]
    public async Task WriteLine_ErasesTheStatusFirstAndTheSpinnerStops()
    {
        using var writer = Writer();
        writer.Status("ody scan: [1/2] npm a");

        writer.WriteLine("ody scan: npm/a: registry blew up");
        writer.Tick();

        await Assert.That(_terminal.ToString()).EndsWith($"{Erase}ody scan: npm/a: registry blew up\n")
            .Because("a line written over the status would keep its tail, and a later tick would draw over the line");
    }

    [Test]
    public async Task WriteLine_WithNoStatus_PassesThroughUnchanged()
    {
        using var writer = Writer();

        writer.WriteLine("ody scan: done, 1 integrations, 0 reports, 0 failed");

        await Assert.That(_terminal.ToString()).IsEqualTo("ody scan: done, 1 integrations, 0 reports, 0 failed\n");
    }

    [Test]
    public async Task Status_LongerThanTheTerminal_IsCut()
    {
        using var writer = Writer(width: 12);

        writer.Status("ody scan: [1/2] npm a-long-name");

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan:{EraseToEnd}")
            .Because("a line that wraps leaves its first row behind when it is drawn again");
    }

    [Test]
    public async Task Status_WithControlCharacters_StripsThem()
    {
        using var writer = Writer();

        writer.Status("ody scan: evil\npkg\u001b[2J");

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan: evilpkg[2J{EraseToEnd}")
            .Because("a name from the scanned repository must not break the line or move the cursor");
    }

    [Test]
    public async Task Status_WhenTheWidthCannotBeRead_IsNotCut()
    {
        using var writer = new StatusLineWriter(_terminal, () => throw new IOException("no console"), Timeout.InfiniteTimeSpan);

        writer.Status("ody scan: [1/2] npm a");

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan: [1/2] npm a{EraseToEnd}");
    }

    [Test]
    public async Task Status_WhenTheTerminalFails_StopsDrawingWithoutThrowing()
    {
        using var writer = new StatusLineWriter(new FailingWriter(), () => 80, Timeout.InfiniteTimeSpan);

        await Assert.That(() =>
            {
                writer.Status("ody scan: [1/2] npm a");
                writer.Tick();
                writer.Status("ody scan: [2/2] npm b");
            })
            .ThrowsNothing()
            .Because("the progress display must never fail the scan");
    }

    [Test]
    public async Task Clear_ErasesTheStatus()
    {
        using var writer = Writer();
        writer.Status("ody scan: [1/2] npm a");

        writer.Clear();
        writer.Clear();

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan: [1/2] npm a{EraseToEnd}{Erase}");
    }

    [Test]
    public async Task Dispose_ErasesTheStatus()
    {
        var writer = Writer();
        writer.Status("ody scan: [1/2] npm a");

        writer.Dispose();

        await Assert.That(_terminal.ToString()).EndsWith(Erase)
            .Because("an interrupted scan must not leave the status under the shell prompt");
    }

    private StatusLineWriter Writer(int width = 80) => new(_terminal, () => width, Timeout.InfiniteTimeSpan);

    private sealed class FailingWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(string? value) => throw new IOException("terminal gone");
    }
}
