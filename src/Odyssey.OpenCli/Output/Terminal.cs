using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>Whether ody's streams are terminals that take ANSI codes, and whether the user allows color.</summary>
internal static class Terminal
{
    public static bool StdoutTakesAnsi => !Console.IsOutputRedirected && TakesAnsi(Console.Out);

    public static bool StderrTakesAnsi => !Console.IsErrorRedirected && TakesAnsi(Console.Error);

    /// <summary>
    /// Color is off under <c>--json</c>, with <c>--no-color</c>, or when <c>NO_COLOR</c> is set to anything
    /// (no-color.org).
    /// </summary>
    public static bool ColorAllowed(bool json, bool noColorFlag, string? noColorVariable) =>
        !json && !noColorFlag && string.IsNullOrEmpty(noColorVariable);

    private static bool TakesAnsi(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) }).Profile.Capabilities.Ansi;
}
