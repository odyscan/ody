using System.Text;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Output;

/// <summary>Whether stdout and stderr are terminals that take ANSI codes, and whether color is turned off.</summary>
public static class Terminal
{
    public static bool StdoutTakesAnsi => !Console.IsOutputRedirected && TakesAnsi(Console.Out);

    public static bool StderrTakesAnsi => !Console.IsErrorRedirected && TakesAnsi(Console.Error);

    /// <summary><c>NO_COLOR</c> set to anything turns color off (no-color.org).</summary>
    public static bool NoColorSet => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));

    /// <summary>
    /// Makes the console write UTF-8, so an arrow is not garbled on a Windows code page. Returns the encoding to
    /// hand to <see cref="TryRestoreEncoding"/> on exit, or null when nothing was changed.
    /// </summary>
    public static Encoding? TryUseUtf8()
    {
        var before = Console.OutputEncoding;
        return IsUtf8(before) || !TrySetEncoding(Encoding.UTF8) ? null : before;
    }

    /// <summary>Puts back the encoding <see cref="TryUseUtf8"/> replaced: on Windows the console outlives the process.</summary>
    public static bool TryRestoreEncoding(Encoding? before) => before is not null && TrySetEncoding(before);

    /// <summary>
    /// Whether the terminal can draw more than ASCII. Unix says so in the encoding it starts with. A Windows
    /// console starts on a code page whatever it can draw, so there a switch to UTF-8 that worked counts.
    /// </summary>
    public static bool ShowsUnicode(Encoding startedWith, bool switchedToUtf8, bool onWindows)
    {
        ArgumentNullException.ThrowIfNull(startedWith);

        return IsUtf8(startedWith) || (onWindows && switchedToUtf8);
    }

    private static bool IsUtf8(Encoding encoding) => encoding.CodePage == Encoding.UTF8.CodePage;

    private static bool TrySetEncoding(Encoding encoding)
    {
        try
        {
            Console.OutputEncoding = encoding;
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool TakesAnsi(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) }).Profile.Capabilities.Ansi;
}
