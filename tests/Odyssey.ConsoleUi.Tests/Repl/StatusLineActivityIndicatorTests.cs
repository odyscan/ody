using Odyssey.ConsoleUi.Output;
using Odyssey.ConsoleUi.Repl;
using Odyssey.Tests.Common;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class StatusLineActivityIndicatorTests
{
    private const string Erase = "\r\u001b[2K";
    private const string EraseToEnd = "\u001b[K";

    private readonly StringWriter _terminal = new();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UnixEpoch);

    [Test]
    public async Task Start_ShowsTheLabelOnceTheCommandHasRunAMoment()
    {
        using var status = Status();

        new StatusLineActivityIndicator(status).Start("scan");
        var atOnce = _terminal.ToString();
        _time.Advance(TimeSpan.FromSeconds(1));
        status.Tick();

        await Assert.That(atOnce).IsEmpty();
        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- scan, 1s{EraseToEnd}");
    }

    [Test]
    public async Task Stop_ErasesTheLineAndIsSafeToRepeat()
    {
        using var status = Status();
        var activity = new StatusLineActivityIndicator(status).Start("scan");
        status.Status("ody scan: [1/2] npm a");

        activity.Stop();
        activity.Stop();

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan: [1/2] npm a{EraseToEnd}{Erase}");
    }

    [Test]
    public async Task Stop_LeavesTheLineAndTheClockToTheCommandsNextStatus()
    {
        using var status = Status();
        var activity = new StatusLineActivityIndicator(status).Start("scan");
        _time.Advance(TimeSpan.FromSeconds(30));
        activity.Stop();

        status.Status("ody scan: [1/2] npm a");

        await Assert.That(_terminal.ToString()).IsEqualTo($"\r- ody scan: [1/2] npm a, 30s{EraseToEnd}")
            .Because("stdout output stops the activity, and the command still has progress to show and has run for 30 seconds");
    }

    private StatusLineWriter Status() => new(_terminal, () => 80, Timeout.InfiniteTimeSpan) { Time = _time };
}
