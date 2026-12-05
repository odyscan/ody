using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>Draws <see cref="ReplActivityLine"/> while a command runs, until it writes its first byte.</summary>
/// <remarks>
/// Writes control codes straight to the writer, not through a Spectre live display: a command builds its
/// own <c>IAnsiConsole</c> over the same stdout, so a live display could not tell when it starts writing.
/// </remarks>
public sealed class ConsoleReplActivityIndicator(
    IAnsiConsole console,
    ILogger<ConsoleReplActivityIndicator> logger,
    TimeSpan? firstDrawDelay = null,
    TimeSpan? frameInterval = null) : IReplActivityIndicator
{
    private static readonly TimeSpan DefaultFirstDrawDelay = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan DefaultFrameInterval = TimeSpan.FromMilliseconds(100);

    public IReplActivity Start(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        return new RunningActivity(
            console,
            logger,
            label,
            firstDrawDelay ?? DefaultFirstDrawDelay,
            frameInterval ?? DefaultFrameInterval);
    }

    private sealed class RunningActivity : IReplActivity
    {
        private const char Escape = (char)27;
        private static readonly string EraseLine = $"\r{Escape}[2K";
        private static readonly string EraseToEndOfLine = $"{Escape}[K";

        private readonly Lock _gate = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly Stopwatch _elapsed = Stopwatch.StartNew();
        private readonly IAnsiConsole _console;
        private readonly ILogger _logger;
        private readonly TextWriter _output;
        private readonly Spinner _spinner;
        private readonly string _label;
        private readonly TimeSpan _frameInterval;

        private bool _stopped;
        private bool _drawn;

        public RunningActivity(
            IAnsiConsole console, ILogger logger, string label, TimeSpan firstDrawDelay, TimeSpan frameInterval)
        {
            _console = console;
            _logger = logger;
            _output = console.Profile.Out.Writer;
            _label = label;
            _frameInterval = frameInterval;

            _spinner = console.Profile.Capabilities.Unicode ? Spinner.Known.Dots : Spinner.Known.Line;

            if (!console.Profile.Capabilities.Ansi)
            {
                _stopped = true;
                return;
            }

            _ = DrawUntilStoppedAsync(firstDrawDelay, _cts.Token);
        }

        public void Stop()
        {
            lock (_gate)
            {
                if (_stopped)
                {
                    return;
                }

                _stopped = true;

                if (_drawn)
                {
                    _output.Write(EraseLine);
                    _output.Flush();
                }
            }

            _cts.Cancel();
        }

        private async Task DrawUntilStoppedAsync(TimeSpan firstDrawDelay, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(firstDrawDelay, cancellationToken).ConfigureAwait(false);

                for (var tick = 0; ; tick++)
                {
                    lock (_gate)
                    {
                        if (_stopped)
                        {
                            return;
                        }

                        var line = ReplActivityLine.Render(
                            _spinner, _label, tick, _elapsed.Elapsed, _console.Profile.Width - 1);

                        _output.Write($"\r{line}{EraseToEndOfLine}");
                        _output.Flush();
                        _drawn = true;
                    }

                    await Task.Delay(_frameInterval, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogInformation(ex, "The activity line stopped: its writer failed.");
                lock (_gate)
                {
                    _stopped = true;
                }
            }
        }
    }
}
