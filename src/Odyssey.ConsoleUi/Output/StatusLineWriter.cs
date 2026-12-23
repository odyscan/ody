using System.Globalization;
using System.Text;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Output;

/// <summary>
/// Stderr on a terminal: <see cref="Status"/> keeps one line with a spinner and the time it has been up, and any
/// other write erases that line first and stops the spinner until the next status.
/// </summary>
public sealed class StatusLineWriter(TextWriter inner, Func<int> width, TimeSpan frameInterval) : TextWriter
{
    private const char Escape = (char)27;
    private static readonly string EraseLine = $"\r{Escape}[2K";
    private static readonly string EraseToEndOfLine = $"{Escape}[K";
    private static readonly TimeSpan QuietStart = TimeSpan.FromMilliseconds(200);

    private readonly Lock _gate = new();
    private readonly TextWriter _inner = inner;
    private Timer? _spinner;
    private string? _status;
    private DateTimeOffset? _upSince;
    private DateTimeOffset? _quietUntil;
    private bool _drawn;
    private bool _broken;
    private int _frame;

    /// <summary>Wraps stderr when it is a terminal that takes ANSI codes. Otherwise returns stderr as is.</summary>
    /// <param name="unicode">See <see cref="Terminal.ShowsUnicode"/>. ASCII is the safe choice.</param>
    public static TextWriter ForConsole(bool unicode = false) =>
        Terminal.StderrTakesAnsi
            ? new StatusLineWriter(Console.Error, () => Console.WindowWidth, TimeSpan.FromMilliseconds(100)) { Unicode = unicode }
            : Console.Error;

    /// <summary>Braille spinner frames and a middle dot before the time, in place of their ASCII forms.</summary>
    internal bool Unicode { get; init; }

    internal TimeProvider Time { get; init; } = TimeProvider.System;

    private IReadOnlyList<string> Frames => Unicode ? Spinner.Known.Dots.Frames : Spinner.Known.Line.Frames;

    /// <summary>Whether stderr lines may be colored; set once the command line is read.</summary>
    public bool Colored { get; set; }

    public override Encoding Encoding => _inner.Encoding;

    public override IFormatProvider FormatProvider => _inner.FormatProvider;

    /// <summary>Shows <paramref name="line"/>: at once if no status is up, else at the next tick.</summary>
    public void Status(string line)
    {
        lock (_gate)
        {
            if (_broken)
            {
                return;
            }

            _quietUntil = null;
            Keep(line);
            if (!_drawn)
            {
                Draw();
            }
        }
    }

    /// <summary>
    /// Starts a command's line: restarts the clock and shows <paramref name="label"/> once the command has run
    /// for a moment, so a quick command draws nothing.
    /// </summary>
    public void Begin(string label)
    {
        lock (_gate)
        {
            if (_broken)
            {
                return;
            }

            EraseStatus();
            _upSince = Time.GetUtcNow();
            _quietUntil = _upSince + QuietStart;
            Keep(label);
        }
    }

    public void Tick()
    {
        lock (_gate)
        {
            if (_status is not null && !_broken && !(Time.GetUtcNow() < _quietUntil))
            {
                Draw();
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            EraseStatus();
        }
    }

    public override void Write(char value) => Forward(() => _inner.Write(value));

    public override void Write(string? value) => Forward(() => _inner.Write(value));

    public override void Write(char[] buffer, int index, int count) => Forward(() => _inner.Write(buffer, index, count));

    public override void WriteLine(string? value) => Forward(() => _inner.WriteLine(value));

    public override void Flush() => _inner.Flush();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _spinner?.Dispose();
            Clear();
        }

        base.Dispose(disposing);
    }

    private void Forward(Action write)
    {
        lock (_gate)
        {
            EraseStatus();
            write();
        }
    }

    private void Keep(string line)
    {
        _status = line.WithoutControlCharacters();
        _upSince ??= Time.GetUtcNow();
        _spinner ??= new Timer(_ => Tick(), null, frameInterval, frameInterval);
    }

    private void Draw()
    {
        try
        {
            var frame = Frames[_frame++ % Frames.Count];
            var line = $"{frame} {_status}{ElapsedSuffix()}";
            var room = Width() - 1;
            var shown = room <= 0 || line.Length <= room ? line : line[..room];
            _inner.Write($"\r{(Colored ? Painted(shown, frame.Length) : shown)}{EraseToEndOfLine}");
            _inner.Flush();
            _drawn = true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            _broken = true;
            _status = null;
            _spinner?.Dispose();
        }
    }

    private static string Painted(string shown, int frameLength) =>
        shown.Length <= frameLength
            ? Ink.Accent.Ansi(shown)
            : Ink.Accent.Ansi(shown[..frameLength]) + Ink.Dim.Ansi(shown[frameLength..]);

    /// <summary>Empty in the first second, so a quick step shows no time.</summary>
    private string ElapsedSuffix()
    {
        var up = _upSince is { } since ? Time.GetUtcNow() - since : TimeSpan.Zero;
        var separator = Unicode ? " · " : ", ";
        return up switch
        {
            { TotalSeconds: < 1 } => string.Empty,
            { TotalMinutes: < 1 } => string.Create(CultureInfo.InvariantCulture, $"{separator}{up.Seconds}s"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{separator}{(int)up.TotalMinutes}m{up.Seconds}s"),
        };
    }

    private int Width()
    {
        try
        {
            return width();
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private void EraseStatus()
    {
        _status = null;
        if (!_drawn)
        {
            return;
        }

        _drawn = false;
        _inner.Write(EraseLine);
        _inner.Flush();
    }
}
