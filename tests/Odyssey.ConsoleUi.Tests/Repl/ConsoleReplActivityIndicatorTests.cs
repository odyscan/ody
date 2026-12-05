using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using Odyssey.ConsoleUi.Repl;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ConsoleReplActivityIndicatorTests
{
    private static readonly string EraseLine = "\r" + (char)27 + "[2K";
    private static readonly string EraseToEndOfLine = ((char)27) + "[K";

    [Test]
    public async Task Start_CommandFinishesBeforeTheFirstDraw_WritesNothing()
    {
        var (console, writer) = Recording(AnsiSupport.Yes);
        var indicator = new ConsoleReplActivityIndicator(console, NullLogger<ConsoleReplActivityIndicator>.Instance);

        indicator.Start("report list").Stop();

        await Assert.That(writer.Text).IsEmpty();
    }

    [Test]
    public async Task Start_LongCommand_DrawsTheLineThenErasesItOnStop()
    {
        var (console, writer) = Recording(AnsiSupport.Yes);
        var indicator = Fast(console);

        var activity = indicator.Start("scan");
        await WaitForAsync(writer, "scan");
        activity.Stop();

        await Assert.That(writer.Text).Contains("scan…");
        await Assert.That(writer.Text.EndsWith(EraseLine, StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Start_StoppedTwice_ErasesOnlyOnce()
    {
        var (console, writer) = Recording(AnsiSupport.Yes);
        var indicator = Fast(console);

        var activity = indicator.Start("scan");
        await WaitForAsync(writer, "scan");
        activity.Stop();
        var afterFirstStop = writer.Text;
        activity.Stop();

        await Assert.That(writer.Text).IsEqualTo(afterFirstStop);
    }

    [Test]
    public async Task Start_ConsoleWithoutAnsi_WritesNothing()
    {
        var (console, writer) = Recording(AnsiSupport.No);
        var indicator = Fast(console);

        var activity = indicator.Start("scan");
        await Task.Delay(100);
        activity.Stop();

        await Assert.That(writer.Text).IsEmpty();
    }

    [Test]
    public async Task Start_ConsoleWithoutUnicode_DrawsTheAsciiFramesInstead()
    {
        var (console, writer) = Recording(AnsiSupport.Yes);
        console.Profile.Capabilities.Unicode = false;
        var indicator = Fast(console);

        var activity = indicator.Start("scan");
        await WaitForAsync(writer, "scan");
        activity.Stop();

        await Assert.That(writer.Text).Contains("- scan…");
        await Assert.That(writer.Text).DoesNotContain("⠋");
    }

    [Test]
    public async Task Start_NarrowConsole_NeverDrawsPastTheLastColumn()
    {
        var (console, writer) = Recording(AnsiSupport.Yes);
        console.Profile.Width = 12;
        var indicator = Fast(console);

        var activity = indicator.Start("a-very-long-command-name");
        await WaitForAsync(writer, "a-very");
        activity.Stop();

        var longestDrawnLine = writer.Text
            .Split('\r', StringSplitOptions.RemoveEmptyEntries)
            .Max(frame => frame.Replace(EraseToEndOfLine, string.Empty, StringComparison.Ordinal).Length);

        await Assert.That(longestDrawnLine).IsLessThanOrEqualTo(11);
    }

    [Test]
    public async Task Start_WriterThatFails_LogsTheExceptionAtInformation()
    {
        var writer = new ThrowingWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
        });
        var logger = new CapturingLogger<ConsoleReplActivityIndicator>();
        var indicator = new ConsoleReplActivityIndicator(
            console, logger, firstDrawDelay: TimeSpan.Zero, frameInterval: TimeSpan.FromMilliseconds(10));

        var activity = indicator.Start("scan");
        for (var attempt = 0; attempt < 100 && logger.Entries.Count == 0; attempt++)
        {
            await Task.Delay(20);
        }

        activity.Stop();
        var entry = logger.Entries.Single();
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Information);
        await Assert.That(entry.Exception).IsNotNull();
    }

    [Test]
    public async Task Start_WriterThatFails_StopsQuietlyInsteadOfFaulting()
    {
        var writer = new ThrowingWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false },
        });

        var activity = Fast(console).Start("scan");
        for (var attempt = 0; attempt < 100 && !writer.Attempted; attempt++)
        {
            await Task.Delay(20);
        }

        await Assert.That(writer.Attempted).IsTrue();
        await Assert.That(activity.Stop).ThrowsNothing();
    }

    private static readonly ProfileEnrichment WithoutCiEnrichersThatForceAnsi = new() { UseDefaultEnrichers = false };

    private static ConsoleReplActivityIndicator Fast(IAnsiConsole console) =>
        new(console, NullLogger<ConsoleReplActivityIndicator>.Instance, firstDrawDelay: TimeSpan.Zero, frameInterval: TimeSpan.FromMilliseconds(10));

    private static (IAnsiConsole Console, SyncWriter Writer) Recording(AnsiSupport ansi)
    {
        var writer = new SyncWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = ansi,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),

            Enrichment = WithoutCiEnrichersThatForceAnsi,
        });
        console.Profile.Width = 200;
        return (console, writer);
    }

    private static async Task WaitForAsync(SyncWriter writer, string fragment)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (writer.Text.Contains(fragment, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"'{fragment}' was never written.");
    }

    /// <summary>Stands in for a terminal that went away mid-command.</summary>
    private sealed class ThrowingWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public bool Attempted { get; private set; }

        public override void Write(string? value)
        {
            Attempted = true;
            throw new IOException("the pipe is closed");
        }

        public override void Write(char value) => Write(value.ToString());
    }

    /// <summary>The indicator draws from a background loop, so the test's reads must not race its writes.</summary>
    private sealed class SyncWriter : TextWriter
    {
        private readonly StringBuilder _buffer = new();

        public override Encoding Encoding => Encoding.UTF8;

        public string Text
        {
            get
            {
                lock (_buffer)
                {
                    return _buffer.ToString();
                }
            }
        }

        public override void Write(char value)
        {
            lock (_buffer)
            {
                _buffer.Append(value);
            }
        }

        public override void Write(string? value)
        {
            lock (_buffer)
            {
                _buffer.Append(value);
            }
        }
    }
}
