using System.Text;
using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// Stderr on a terminal: <see cref="Status"/> keeps one line with a spinner that rewrites itself, and any other
/// write erases that line first and stops the spinner until the next status.
/// </summary>
internal sealed class StatusLineWriter(TextWriter inner, Func<int> width, TimeSpan frameInterval) : TextWriter
{
    private const char Escape = (char)27;
    private static readonly IReadOnlyList<string> Frames = Spinner.Known.Line.Frames;
    private static readonly string EraseLine = $"\r{Escape}[2K";
    private static readonly string EraseToEndOfLine = $"{Escape}[K";

    private readonly Lock _gate = new();
    private readonly TextWriter _inner = inner;
    private Timer? _spinner;
    private string? _status;
    private bool _drawn;
    private bool _broken;
    private int _frame;

    /// <summary>Wraps stderr when it is a terminal that takes ANSI codes. Otherwise returns stderr as is.</summary>
    public static TextWriter ForConsole() =>
        !Console.IsErrorRedirected && TakesAnsi(Console.Error)
            ? new StatusLineWriter(Console.Error, () => Console.WindowWidth, TimeSpan.FromMilliseconds(100))
            : Console.Error;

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

            _status = line.WithoutControlCharacters();
            _spinner ??= new Timer(_ => Tick(), null, frameInterval, frameInterval);
            if (!_drawn)
            {
                Draw();
            }
        }
    }

    public void Tick()
    {
        lock (_gate)
        {
            if (_status is not null && !_broken)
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

    private static bool TakesAnsi(TextWriter error) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(error) }).Profile.Capabilities.Ansi;

    private void Forward(Action write)
    {
        lock (_gate)
        {
            EraseStatus();
            write();
        }
    }

    private void Draw()
    {
        try
        {
            var line = $"{Frames[_frame++ % Frames.Count]} {_status}";
            var room = Width() - 1;
            _inner.Write($"\r{(room <= 0 || line.Length <= room ? line : line[..room])}{EraseToEndOfLine}");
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
