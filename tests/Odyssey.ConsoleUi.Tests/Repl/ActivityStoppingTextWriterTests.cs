using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ActivityStoppingTextWriterTests
{
    [Test]
    [Arguments("char")]
    [Arguments("string")]
    [Arguments("buffer")]
    [Arguments("line")]
    public async Task Write_AnyOverload_StopsTheActivityAndPassesTheBytesOn(string overload)
    {
        var (writer, inner, events) = Wrapped();

        switch (overload)
        {
            case "char": writer.Write('x'); break;
            case "string": writer.Write("x"); break;
            case "buffer": writer.Write(['p', 'x', 'q'], 1, 1); break;
            default: writer.WriteLine("x"); break;
        }

        await Assert.That(events).IsEquivalentTo(["start:scan", "stop"]);
        await Assert.That(inner.ToString()).StartsWith("x");
    }

    [Test]
    public async Task Flush_CarriesNoBytes_LeavesTheActivityRunning()
    {
        var (writer, _, events) = Wrapped();

        writer.Flush();
        await writer.FlushAsync();

        await Assert.That(events).IsEquivalentTo(["start:scan"]);
    }

    [Test]
    public async Task Wrap_NoActivity_ReturnsTheWriterUnchanged()
    {
        var inner = new StringWriter();

        await Assert.That(ActivityStoppingTextWriter.Wrap(inner, activity: null)).IsSameReferenceAs(inner);
    }

    private static (TextWriter Writer, StringWriter Inner, List<string> Events) Wrapped()
    {
        var events = new List<string>();
        var indicator = new FakeReplActivityIndicator(events);
        var activity = indicator.Start("scan");
        var inner = new StringWriter();

        return (ActivityStoppingTextWriter.Wrap(inner, activity), inner, events);
    }
}
