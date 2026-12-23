using System.Text;
using Odyssey.ConsoleUi.Output;
using Odyssey.Tests.Common;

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
    public async Task Status_WhenColored_DrawsTheSpinnerInTheAccentAndTheRestDim()
    {
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Colored = true };

        writer.Status("ody scan: checking advisories");

        await Assert.That(_terminal.ToString())
            .IsEqualTo($"\r\u001b[36m-\u001b[0m\u001b[2m ody scan: checking advisories\u001b[0m{EraseToEnd}");
    }

    [Test]
    public async Task Status_OnATerminalThatShowsUnicode_DrawsBrailleDots()
    {
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Unicode = true };

        writer.Status("ody scan: checking advisories");
        writer.Tick();

        await Assert.That(_terminal.ToString())
            .IsEqualTo($"\r⠋ ody scan: checking advisories{EraseToEnd}\r⠙ ody scan: checking advisories{EraseToEnd}");
    }

    [Test]
    public async Task Status_WhenColoredAndCutToTheSpinner_PaintsOnlyTheSpinner()
    {
        using var writer = new StatusLineWriter(_terminal, () => 2, Timeout.InfiniteTimeSpan) { Colored = true };

        writer.Status("ody scan: checking advisories");

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r\u001b[36m-\u001b[0m{EraseToEnd}");
    }

    [Test]
    [Arguments(0, false, "")]
    [Arguments(12, false, ", 12s")]
    [Arguments(72, false, ", 1m12s")]
    [Arguments(72, true, " · 1m12s")]
    public async Task Tick_ShowsHowLongTheStatusHasBeenUp(int seconds, bool unicode, string elapsed)
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = time, Unicode = unicode };
        writer.Status("ody scan: [1/2] npm a");

        time.Advance(TimeSpan.FromSeconds(seconds));
        writer.Status("ody scan: [2/2] npm b");
        writer.Tick();

        await Assert.That(_terminal.ToString()).EndsWith($" ody scan: [2/2] npm b{elapsed}{EraseToEnd}")
            .Because("the time tells a slow step from a hung one, a newer status keeps the clock, and ASCII frames get an ASCII separator");
    }

    [Test]
    public async Task Clear_KeepsTheClock()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = time };
        writer.Status("ody scan: [1/2] npm a");
        time.Advance(TimeSpan.FromSeconds(30));

        writer.Clear();
        writer.Status("ody scan: [2/2] npm b");

        await Assert.That(_terminal.ToString()).EndsWith($"\r\\ ody scan: [2/2] npm b, 30s{EraseToEnd}")
            .Because("in the shell every stdout write clears the line, and the command has still run for 30 seconds");
    }

    [Test]
    public async Task Begin_ShowsTheLabelOnlyOnceTheCommandHasRunAMoment()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = time };

        writer.Begin("scan");
        time.Advance(TimeSpan.FromMilliseconds(199));
        writer.Tick();
        var early = _terminal.ToString();
        time.Advance(TimeSpan.FromMilliseconds(1));
        writer.Tick();

        await Assert.That(early).IsEmpty().Because("a quick command must not flash a line");
        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- scan{EraseToEnd}");
    }

    [Test]
    public async Task Begin_CommandFinishesBeforeTheFirstDraw_WritesNothing()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = time };

        writer.Begin("report list");
        writer.Clear();
        time.Advance(TimeSpan.FromSeconds(1));
        writer.Tick();

        await Assert.That(_terminal.ToString()).IsEmpty();
    }

    [Test]
    public async Task Begin_RestartsTheClock()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = time };
        writer.Status("ody scan: [1/2] npm a");
        time.Advance(TimeSpan.FromSeconds(30));

        writer.Begin("discover");
        time.Advance(TimeSpan.FromSeconds(2));
        writer.Tick();

        await Assert.That(_terminal.ToString()).EndsWith($" discover, 2s{EraseToEnd}")
            .Because("each shell command is timed on its own");
    }

    [Test]
    public async Task Status_AfterBegin_DrawsAtOnce()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        using var writer = new StatusLineWriter(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = time };
        writer.Begin("scan");

        writer.Status("ody scan: [1/2] npm a");

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan: [1/2] npm a{EraseToEnd}")
            .Because("a command that reports progress is not a quick one");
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
