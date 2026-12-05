using System.Text;
using PrettyPrompt.Consoles;

namespace Odyssey.ConsoleUi.Tests.Repl;

/// <summary>
/// Feeds scripted keys to the real PrettyPrompt loop. Running out of keys throws, so a prompt that waits
/// for more, such as after a swallowed Enter, fails the test instead of hanging it.
/// </summary>
internal sealed class FakePromptConsole : IConsole
{
    private readonly Queue<ConsoleKeyInfo> _keys = new();

    /// <summary>Everything PrettyPrompt rendered, for diagnostics only.</summary>
    public StringBuilder Output { get; } = new();

    public FakePromptConsole Type(string text)
    {
        foreach (var c in text)
        {
            _ = Enqueue(c, ToConsoleKey(c), shift: char.IsUpper(c));
        }

        return this;
    }

    public FakePromptConsole Enter() => Key(ConsoleKey.Enter, '\r');

    public FakePromptConsole Tab() => Key(ConsoleKey.Tab, '\t');

    public FakePromptConsole Escape() => Key(ConsoleKey.Escape, '\x1b');

    public FakePromptConsole UpArrow() => Key(ConsoleKey.UpArrow, '\0');

    public FakePromptConsole DownArrow() => Key(ConsoleKey.DownArrow, '\0');

    public FakePromptConsole ShiftEnter() => Key(ConsoleKey.Enter, '\r', shift: true);

    public FakePromptConsole CtrlD() => Key(ConsoleKey.D, '\x04', control: true);

    public FakePromptConsole CtrlDOnTheDigitFourKey() => Key(ConsoleKey.D4, '\x04', control: true);

    private FakePromptConsole Key(ConsoleKey key, char keyChar, bool shift = false, bool alt = false, bool control = false) =>
        Enqueue(keyChar, key, shift, alt, control);

    private FakePromptConsole Enqueue(char keyChar, ConsoleKey key, bool shift = false, bool alt = false, bool control = false)
    {
        _keys.Enqueue(new ConsoleKeyInfo(keyChar, key, shift, alt, control));
        return this;
    }

    private static ConsoleKey ToConsoleKey(char c) => c switch
    {
        >= 'a' and <= 'z' => (ConsoleKey)(c - 'a' + (int)ConsoleKey.A),
        >= 'A' and <= 'Z' => (ConsoleKey)(c - 'A' + (int)ConsoleKey.A),
        >= '0' and <= '9' => (ConsoleKey)(c - '0' + (int)ConsoleKey.D0),
        ' ' => ConsoleKey.Spacebar,
        '-' => ConsoleKey.OemMinus,
        _ => ConsoleKey.NoName,
    };

    public ConsoleKeyInfo ReadKey(bool intercept) =>
        _keys.Count > 0
            ? _keys.Dequeue()
            : throw new InvalidOperationException(
                "Scripted keys exhausted — the prompt is waiting for input the test did not script.");

    public bool KeyAvailable => false;
    public int CursorTop => 0;
    public int BufferWidth => 200;
    public int WindowHeight => 50;
    public int WindowTop => 0;
    public bool IsErrorRedirected => true;
    public bool CaptureControlC { get; set; }
    public event ConsoleCancelEventHandler? CancelKeyPress { add { } remove { } }

    public void Write(string? value) => Output.Append(value);
    public void WriteLine(string? value) => Output.AppendLine(value);
    public void WriteError(string? value) => Output.Append(value);
    public void WriteErrorLine(string? value) => Output.AppendLine(value);
    public void Write(ReadOnlySpan<char> value) => Output.Append(value);
    public void WriteLine(ReadOnlySpan<char> value) => Output.AppendLine(value.ToString());
    public void WriteError(ReadOnlySpan<char> value) => Output.Append(value);
    public void WriteErrorLine(ReadOnlySpan<char> value) => Output.AppendLine(value.ToString());
    public void Clear() { }
    public void ShowCursor() { }
    public void HideCursor() { }
    public void InitVirtualTerminalProcessing() { }
}
