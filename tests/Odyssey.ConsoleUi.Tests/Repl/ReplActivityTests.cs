using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ReplActivityTests
{
    [Test]
    public async Task WrapWriter_FirstWrite_StopsTheRunningActivity()
    {
        var events = new List<string>();
        var activity = new FakeReplActivityIndicator(events);
        activity.Start("scan");
        ReplActivity.Current = activity;

        try
        {
            var inner = new StringWriter();
            var writer = ReplActivity.WrapWriter(inner);

            writer.WriteLine("warn: the feed timed out");

            await Assert.That(events).IsEquivalentTo(["start:scan", "stop"]);
            await Assert.That(inner.ToString()).Contains("warn: the feed timed out");
        }
        finally
        {
            ReplActivity.Current = null;
        }
    }

    [Test]
    public async Task WrapWriter_NoActivityRunning_StillWritesThrough()
    {
        ReplActivity.Current = null;
        var inner = new StringWriter();

        ReplActivity.WrapWriter(inner).Write("info: idle");

        await Assert.That(inner.ToString()).IsEqualTo("info: idle");
    }

    [Test]
    public async Task WrapWriter_Null_Throws()
    {
        await Assert.That(() => ReplActivity.WrapWriter(null!)).Throws<ArgumentNullException>();
    }
}
